package dev.riderwpfmac

import com.intellij.execution.configurations.GeneralCommandLine
import com.intellij.execution.process.CapturingProcessHandler
import com.intellij.ide.plugins.PluginManagerCore
import com.intellij.openapi.diagnostic.logger
import com.intellij.openapi.extensions.PluginId
import com.intellij.openapi.project.Project
import com.jetbrains.rider.runtime.RiderDotNetActiveRuntimeHost
import java.io.File
import java.nio.file.Path

/** Locates the bundled tools (wpfmac, designer host) and the dotnet CLI Rider uses, and runs `wpfmac build`. */
object WpfMacTools {
    private val LOG = logger<WpfMacTools>()
    private const val BUILD_TIMEOUT_MS = 10 * 60 * 1000

    private fun pluginFile(relative: String, override: String): Path? =
        (System.getProperty(override)?.let { Path.of(it) }
            ?: PluginManagerCore.getPlugin(PluginId.getId(WpfMac.PLUGIN_ID))?.pluginPath?.resolve(relative))
            ?.takeIf { it.toFile().isFile }

    fun cliDll(): Path? = pluginFile("wpfmac/wpfmac.dll", "wpfmac.cli")
    fun hostDll(): Path? = pluginFile("host/Host.dll", "wpfmac.host")

    fun dotnet(project: Project): String =
        RiderDotNetActiveRuntimeHost.Companion.getInstance(project).dotNetCoreRuntime.value?.cliExePath?.toString() ?: "dotnet"

    /** Runs `wpfmac build`; blocking, call it off the EDT. */
    fun build(project: Project, csproj: Path): WpfMac.BuildResult {
        val cli = cliDll() ?: return WpfMac.BuildResult(null, emptyList(), listOf("wpfmac was not found in the plugin folder; reinstall the plugin."))
        val dotnet = dotnet(project)
        val cmd = GeneralCommandLine(dotnet, cli.toString(), "build", csproj.toString())
            .withWorkDirectory(csproj.parent.toFile())
            .withParentEnvironmentType(GeneralCommandLine.ParentEnvironmentType.CONSOLE)
        // wpfmac calls `dotnet build`; IDEs started from a desktop launcher (macOS, Linux) do not inherit the shell PATH.
        File(dotnet).parent?.let { cmd.withEnvironment("PATH", it + File.pathSeparator + (cmd.parentEnvironment["PATH"] ?: "")) }
        val out = CapturingProcessHandler(cmd).runProcess(BUILD_TIMEOUT_MS)
        LOG.info("wpfmac build $csproj: exit ${out.exitCode}\n${out.stdout}\n${out.stderr}")
        return WpfMac.parseBuildOutput(out.stdout + "\n" + out.stderr, if (out.isTimeout) -1 else out.exitCode)
    }
}
