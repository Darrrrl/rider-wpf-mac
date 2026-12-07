package dev.riderwpfmac

import java.nio.file.Files
import java.nio.file.Path
import kotlin.io.path.extension
import kotlin.io.path.isRegularFile
import kotlin.io.path.name
import kotlin.io.path.readText

/** IDE-free logic shared by the run configuration; unit-tested in WpfMacTest. */
object WpfMac {
    const val PLUGIN_ID = "dev.riderwpfmac"
    const val NOTIFICATION_GROUP = "WPF on Mac"
    private const val DLL_PREFIX = "wpfmac-dll: "
    private const val GENERATED_PREFIX = ".librewpf."

    data class BuildResult(val dll: String?, val warnings: List<String>, val errors: List<String>) {
        val succeeded get() = dll != null && errors.isEmpty()
    }

    /** Parses `wpfmac build` output. MSBuild prints each diagnostic twice (inline and in the summary), so dedupe. */
    fun parseBuildOutput(output: String, exitCode: Int): BuildResult {
        val lines = output.lines().map { it.trim() }
        val dll = lines.lastOrNull { it.startsWith(DLL_PREFIX) }?.removePrefix(DLL_PREFIX)?.takeIf { exitCode == 0 }
        val errors = lines.filter { it.startsWith("error:") || it.contains(": error ") }.distinct()
        val warnings = lines.filter { it.startsWith("warning:") || it.startsWith("warning WPFMAC") || it.contains(": warning ") }.distinct()
        return BuildResult(dll, warnings, if (exitCode != 0 && errors.isEmpty()) listOf("wpfmac exited with code $exitCode") else errors)
    }

    /** The user's project file in [dir]: the single .csproj that is not one of our generated siblings. */
    fun findProject(dir: Path): Path? =
        Files.list(dir).use { s -> s.filter { it.isRegularFile() && it.extension == "csproj" && !it.name.startsWith(GENERATED_PREFIX) }.toList() }
            .singleOrNull()

    fun isWpfProject(csproj: Path): Boolean {
        val text = csproj.readText()
        return Regex("<UseWPF>\\s*true\\s*</UseWPF>", RegexOption.IGNORE_CASE).containsMatchIn(text) ||
            text.contains("Microsoft.NET.Sdk.WindowsDesktop") || text.contains("LibreWPF.Sdk")
    }

    /** The nearest WPF project at or above [file] (a .xaml, .cs or .csproj). */
    fun findWpfProjectFor(file: Path): Path? =
        generateSequence(if (Files.isDirectory(file)) file else file.parent) { it.parent }
            .mapNotNull { findProject(it) }
            .firstOrNull()
            ?.takeIf { isWpfProject(it) }

    /** Where wpfmac puts the build output; the before-launch task replaces it with the real path. */
    fun expectedDll(csproj: Path): Path =
        csproj.parent.resolve("bin/librewpf/Debug/net10.0-windows/${csproj.fileName.toString().removeSuffix(".csproj")}.dll")
}
