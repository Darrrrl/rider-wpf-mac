package dev.riderwpfmac

import com.intellij.execution.BeforeRunTask
import com.intellij.execution.BeforeRunTaskProvider
import com.intellij.execution.configurations.RunConfiguration
import com.intellij.execution.runners.ExecutionEnvironment
import com.intellij.notification.NotificationGroupManager
import com.intellij.notification.NotificationType
import com.intellij.openapi.actionSystem.DataContext
import com.intellij.openapi.project.Project
import com.intellij.openapi.util.Key
import java.nio.file.Path

class WpfMacBuildTask : BeforeRunTask<WpfMacBuildTask>(WpfMacBuildTaskProvider.ID)

/** Before-launch step "Build with LibreWPF": runs `wpfmac build` and points the configuration at the output. */
class WpfMacBuildTaskProvider : BeforeRunTaskProvider<WpfMacBuildTask>() {
    companion object {
        val ID: Key<WpfMacBuildTask> = Key.create("WpfMacBuild")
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
        val result = WpfMacTools.build(project, csproj)

        if (result.warnings.isNotEmpty()) notify(project, "LibreWPF build warnings", result.warnings.take(10).joinToString("<br>"), NotificationType.WARNING)
        if (!result.succeeded) return fail(project, result.errors.take(10).joinToString("<br>"))
        config.parameters.exePath = result.dll!!
        return true
    }

    private fun fail(project: Project, message: String): Boolean {
        notify(project, "LibreWPF build failed", message, NotificationType.ERROR)
        return false
    }

    private fun notify(project: Project, title: String, content: String, type: NotificationType) =
        NotificationGroupManager.getInstance().getNotificationGroup(WpfMac.NOTIFICATION_GROUP).createNotification(title, content, type).notify(project)
}
