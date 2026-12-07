package dev.riderwpfmac

import com.intellij.execution.BeforeRunTask
import com.intellij.execution.BeforeRunTaskProvider
import com.intellij.execution.configurations.GeneralCommandLine
import com.intellij.execution.configurations.RunConfiguration
import com.intellij.execution.process.CapturingProcessHandler
import com.intellij.execution.runners.ExecutionEnvironment
import com.intellij.ide.plugins.PluginManagerCore
import com.intellij.notification.NotificationGroupManager
import com.intellij.notification.NotificationType
import com.intellij.openapi.actionSystem.DataContext
import com.intellij.openapi.diagnostic.logger
import com.intellij.openapi.extensions.PluginId
import com.intellij.openapi.project.Project
import com.intellij.openapi.util.Key
import com.jetbrains.rider.runtime.RiderDotNetActiveRuntimeHost
import java.io.File
import java.nio.file.Path

class WpfMacBuildTask : BeforeRunTask<WpfMacBuildTask>(WpfMacBuildTaskProvider.ID)

/** Before-launch step "Build with LibreWPF": runs `wpfmac build` and points the configuration at the output. */
class WpfMacBuildTaskProvider : BeforeRunTaskProvider<WpfMacBuildTask>() {
    companion object {
        val ID: Key<WpfMacBuildTask> = Key.create("WpfMacBuild")
        private val LOG = logger<WpfMacBuildTaskProvider>()
        private const val BUILD_TIMEOUT_MS = 10 * 60 * 1000
    }

    override fun getId() = ID
    override fun getName() = "Build with LibreWPF"
    override fun createTask(configuration: RunConfiguration) =
        if (configuration is WpfMacConfiguration) WpfMacBuildTask().apply { isEnabled = true } else null

    override fun executeTask(context: DataContext, configuration: RunConfiguration, environment: ExecutionEnvironment, task: WpfMacBuildTask): Boolean {
        val config = configuration as? WpfMacConfiguration ?: return false
        val project = config.project
        val csproj = WpfMac.findProject(Path.of(config.parameters.workingDirectory))
            ?: return fail(project, "No .csproj in the working directory '${config.parameters.workingDirectory}'.")
        val cli = cliPath() ?: return fail(project, "wpfmac was not found in the plugin folder; reinstall the plugin.")
        val dotnet = RiderDotNetActiveRuntimeHost.Companion.getInstance(project).dotNetCoreRuntime.value?.cliExePath ?: "dotnet"

        val cmd = GeneralCommandLine(dotnet, cli.toString(), "build", csproj.toString())
            .withWorkDirectory(csproj.parent.toFile())
            .withParentEnvironmentType(GeneralCommandLine.ParentEnvironmentType.CONSOLE)
        // wpfmac calls `dotnet build`; GUI apps on macOS do not inherit the shell PATH.
        File(dotnet).parent?.let { cmd.withEnvironment("PATH", it + File.pathSeparator + (cmd.parentEnvironment["PATH"] ?: "")) }
        val out = CapturingProcessHandler(cmd).runProcess(BUILD_TIMEOUT_MS)
        LOG.info("wpfmac build ${csproj}: exit ${out.exitCode}\n${out.stdout}\n${out.stderr}")
        val result = WpfMac.parseBuildOutput(out.stdout + "\n" + out.stderr, if (out.isTimeout) -1 else out.exitCode)

        if (result.warnings.isNotEmpty()) notify(project, "LibreWPF build warnings", result.warnings.take(10).joinToString("<br>"), NotificationType.WARNING)
        if (!result.succeeded) return fail(project, result.errors.take(10).joinToString("<br>"))
        config.parameters.exePath = result.dll!!
        return true
    }

    private fun cliPath(): Path? =
        (System.getProperty("wpfmac.cli")?.let { Path.of(it) }
            ?: PluginManagerCore.getPlugin(PluginId.getId(WpfMac.PLUGIN_ID))?.pluginPath?.resolve("wpfmac/wpfmac.dll"))
            ?.takeIf { it.toFile().isFile }

    private fun fail(project: Project, message: String): Boolean {
        notify(project, "LibreWPF build failed", message, NotificationType.ERROR)
        return false
    }

    private fun notify(project: Project, title: String, content: String, type: NotificationType) =
        NotificationGroupManager.getInstance().getNotificationGroup(WpfMac.NOTIFICATION_GROUP).createNotification(title, content, type).notify(project)
}
