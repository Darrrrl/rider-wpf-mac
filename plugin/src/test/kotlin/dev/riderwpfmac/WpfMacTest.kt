package dev.riderwpfmac

import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.nio.file.Files
import java.nio.file.Path
import kotlin.io.path.createDirectories
import kotlin.io.path.writeText

class WpfMacTest {
    private val samples = Path.of(System.getProperty("repo.root"), "samples")

    @Test
    fun parsesSuccessfulBuild() {
        val r = WpfMac.parseBuildOutput(
            """
            warning: App: retargeted from 'net8.0-windows' to net10.0-windows for this run only
              App -> /x/bin/librewpf/Debug/net10.0-windows/App.dll
            warning WPFMAC001: App.Native.Beep: P/Invoke user32.dll!MessageBeep: ...
            wpfmac-dll: /x/bin/librewpf/Debug/net10.0-windows/App.dll
            wpfmac-output: /x/bin/librewpf/Debug/net10.0-windows/App
            """.trimIndent(), 0,
        )
        assertTrue(r.succeeded)
        assertEquals("/x/bin/librewpf/Debug/net10.0-windows/App.dll", r.dll)
        assertEquals(2, r.warnings.size)
    }

    @Test
    fun parsesFailedBuildAndDedupesMsbuildErrors() {
        val e = "/x/MainWindow.xaml(28,98): error MC3066: type not found [/x/.librewpf.App.csproj]"
        val r = WpfMac.parseBuildOutput("$e\n\nBuild FAILED.\n$e\n", 1)
        assertFalse(r.succeeded)
        assertNull(r.dll)
        assertEquals(listOf(e), r.errors)
    }

    @Test
    fun exitCodeWithoutMessageStillFails() {
        val r = WpfMac.parseBuildOutput("wpfmac-dll: /x/App.dll", 3)
        assertFalse(r.succeeded)
        assertEquals(listOf("wpfmac exited with code 3"), r.errors)
    }

    @Test
    fun findsSampleProjectFromXamlFile() {
        val xaml = samples.resolve("Mvvm/MainWindow.xaml")
        assertEquals(samples.resolve("Mvvm/Mvvm.csproj"), WpfMac.findWpfProjectFor(xaml))
    }

    @Test
    fun ignoresGeneratedSiblingAndNonWpfProjects() {
        val dir = Files.createTempDirectory("wpfmac").resolve("Lib").createDirectories()
        dir.resolve(".librewpf.Lib.csproj").writeText("<Project><UseWPF>true</UseWPF></Project>")
        dir.resolve("Lib.csproj").writeText("<Project Sdk=\"Microsoft.NET.Sdk\"><PropertyGroup><TargetFramework>net10.0</TargetFramework></PropertyGroup></Project>")
        assertEquals(dir.resolve("Lib.csproj"), WpfMac.findProject(dir))
        assertNull(WpfMac.findWpfProjectFor(dir.resolve("Class1.cs")))
    }

    @Test
    fun expectedDllMatchesWpfmacOutputLayout() {
        assertEquals(
            samples.resolve("Hello/bin/librewpf/Debug/net10.0-windows/Hello.dll"),
            WpfMac.expectedDll(samples.resolve("Hello/Hello.csproj")),
        )
    }
}
