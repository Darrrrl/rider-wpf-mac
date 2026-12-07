package dev.riderwpfmac

import com.intellij.execution.BeforeRunTask
import com.intellij.execution.configurations.ConfigurationFactory
import com.intellij.execution.configurations.ConfigurationTypeBase
import com.intellij.execution.configurations.RunConfiguration
import com.intellij.execution.configurations.RuntimeConfigurationError
import com.intellij.icons.AllIcons
import com.intellij.openapi.project.Project
import com.intellij.openapi.util.Key
import com.jetbrains.rider.build.tasks.BuildSolutionBeforeRunTaskProvider
import com.jetbrains.rider.run.configurations.dotNetExe.DotNetExeConfiguration
import com.jetbrains.rider.run.configurations.dotNetExe.DotNetExeConfigurationFactory
import com.jetbrains.rider.run.configurations.dotNetExe.DotNetExeConfigurationParameters
import com.jetbrains.rider.runtime.dotNetCore.DotNetCoreRuntimeType
import java.nio.file.Files
import java.nio.file.Path

/**
 * "WPF on Mac": Rider's own .NET Executable configuration (editor, run, debugger), plus a before-launch task that builds
 * the WPF project in the working directory through LibreWPF. Rider's "Build Solution" task is off by default because it
 * would build the project with the Windows SDK.
 */
class WpfMacConfigurationType : ConfigurationTypeBase(
    ID, "WPF on Mac", "Build a WPF project with LibreWPF and run or debug it on macOS", AllIcons.RunConfigurations.Application,
) {
    init {
        addFactory(WpfMacConfigurationFactory(this))
    }

    companion object {
        const val ID = "WpfOnMac"
    }
}

class WpfMacConfigurationFactory(type: WpfMacConfigurationType) : ConfigurationFactory(type) {
    override fun getId() = WpfMacConfigurationType.ID

    override fun createTemplateConfiguration(project: Project): RunConfiguration {
        val params = (DotNetExeConfigurationFactory(type).createTemplateConfiguration(project) as DotNetExeConfiguration).parameters
        params.runtimeType = DotNetCoreRuntimeType
        return WpfMacConfiguration("WPF on Mac", project, this, params)
    }

    override fun configureBeforeRunTaskDefaults(providerID: Key<out BeforeRunTask<*>>, task: BeforeRunTask<*>) {
        if (providerID == BuildSolutionBeforeRunTaskProvider.Companion.providerId) task.isEnabled = false
    }
}

class WpfMacConfiguration(name: String, project: Project, factory: ConfigurationFactory, params: DotNetExeConfigurationParameters) :
    DotNetExeConfiguration(name, project, factory, params) {

    /** The executable only exists after the first LibreWPF build, which runs as a before-launch task. */
    override fun checkConfiguration() {
        val dir = parameters.workingDirectory.takeIf { it.isNotBlank() }?.let { Path.of(it) }
        if (dir == null || !Files.isDirectory(dir) || WpfMac.findProject(dir) == null)
            throw RuntimeConfigurationError("Set the working directory to the folder that contains the WPF project's .csproj.")
        if (Files.exists(Path.of(parameters.exePath))) super.checkConfiguration()
    }

    // The base class clones into a plain DotNetExeConfiguration, which would lose this type's checks.
    override fun clone(): RunConfiguration =
        WpfMacConfiguration(name, project, factory!!, parameters.copy()).also {
            it.doCopyOptionsFrom(this)
            copyCopyableDataTo(it)
        }
}
