package dev.riderwpfmac.designer

import com.google.gson.JsonArray
import com.google.gson.JsonObject
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotEquals
import org.junit.Assert.assertTrue
import org.junit.Assert.fail
import org.junit.Test
import java.nio.file.Files
import java.nio.file.Path
import java.nio.file.attribute.FileTime
import kotlin.io.path.readText

/** Runs the real designer host (built by check.sh's .NET step) and checks crash and rebuild recovery. */
class DesignerHostTest {
    private val root = Path.of(System.getProperty("repo.root"))
    private val hostExe = root.resolve("host/Host/bin/Debug/net10.0-windows/Host")
    private val events = mutableListOf<DesignerHost.State>()
    private val hosts = mutableListOf<DesignerHost>()

    private fun host(command: List<String> = listOf(hostExe.toString())): DesignerHost {
        if (command.first() == hostExe.toString()) assertTrue("build the host first (./check.sh): $hostExe", Files.isExecutable(hostExe))
        return DesignerHost(command, { s, _ -> events += s }).also { hosts += it }
    }

    @After
    fun closeHosts() = hosts.forEach { it.close() }

    private fun snapshot(sample: String = "Hello", version: Long = 1, text: String? = null): JsonObject {
        val dir = root.resolve("samples/$sample")
        val dll = dir.resolve("bin/librewpf/Debug/net10.0-windows/$sample.dll")
        assertTrue("build the sample first (./check.sh): $dll", Files.exists(dll))
        fun file(name: String, kind: String, content: String) = JsonObject().apply {
            addProperty("fileName", name); addProperty("kind", kind); addProperty("text", content)
        }
        return JsonObject().apply {
            addProperty("version", version)
            addProperty("primaryFileName", "MainWindow.xaml")
            addProperty("projectAssemblyPath", dll.toString())
            add("files", JsonArray().apply {
                add(file("MainWindow.xaml", "Source", text ?: dir.resolve("MainWindow.xaml").readText()))
                add(file("App.xaml", "AppXaml", dir.resolve("App.xaml").readText()))
            })
        }
    }

    @Test
    fun opensDocumentAndRenders() {
        val state = host().open(snapshot())
        assertEquals(400, state.getAsJsonObject("render").get("width").asInt)
        assertEquals("Window", state.getAsJsonObject("tree").get("type").asString)
    }

    @Test
    fun restartsAfterACrashAndReplaysTheRequest() {
        val h = host()
        h.open(snapshot())
        val firstPid = h.processId!!
        ProcessHandle.of(firstPid).get().destroyForcibly()
        ProcessHandle.of(firstPid).get().onExit().get()

        val state = h.update(snapshot(version = 2, text = snapshot().getAsJsonArray("files")[0].asJsonObject.get("text").asString.replace("Hello, WPF on Mac", "Back again")))

        assertEquals(2, state.get("version").asLong)
        assertFalse(state.getAsJsonObject("render").get("stale").asBoolean)
        assertNotEquals(firstPid, h.processId)
        assertTrue(events.toString(), events.contains(DesignerHost.State.Restarting))
        assertEquals(DesignerHost.State.Running, h.state)
    }

    @Test
    fun disablesAHostThatKeepsCrashing() {
        val h = host(listOf("/bin/sh", "-c", "exit 3"))
        try {
            h.open(snapshot())
            fail("expected HostDisabledException")
        } catch (_: HostDisabledException) {
        }
        assertEquals(DesignerHost.State.Disabled, h.state)
        try {
            h.update(snapshot())
            fail("a disabled host must not restart by itself")
        } catch (_: HostDisabledException) {
        }
        h.reset()
        assertEquals(DesignerHost.State.Stopped, h.state)
    }

    @Test
    fun restartsWhenTheProjectWasRebuilt() {
        val h = host()
        h.open(snapshot())
        val firstPid = h.processId
        val dll = root.resolve("samples/Hello/bin/librewpf/Debug/net10.0-windows/Hello.dll")
        Files.setLastModifiedTime(dll, FileTime.fromMillis(System.currentTimeMillis() + 10_000))

        val state = h.update(snapshot(version = 2))

        assertFalse(state.get("restartRequired").asBoolean)
        assertFalse(state.getAsJsonObject("render").get("stale").asBoolean)
        assertNotEquals(firstPid, h.processId)
    }
}
