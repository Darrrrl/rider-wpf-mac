package dev.riderwpfmac.designer

import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNotNull
import org.junit.Assert.assertTrue
import org.junit.Test
import java.nio.file.Files
import java.nio.file.Path
import java.util.concurrent.LinkedBlockingQueue
import java.util.concurrent.TimeUnit
import kotlin.io.path.readText
import kotlin.io.path.writeText

/**
 * The preview pipeline against the real designer host. Also the M4 latency measurement: time from an edit to the
 * decoded image, including the debounce, recorded in build/reports/designer-latency.md.
 */
class PreviewControllerTest {
    private val root = Path.of(System.getProperty("repo.root"))
    private val hostExe = root.resolve("host/Host/bin/Debug/net10.0-windows/Host")
    private val results = LinkedBlockingQueue<PreviewResult>()
    private val closeables = mutableListOf<AutoCloseable>()

    @After
    fun close() = closeables.reversed().forEach { it.close() }

    private fun controller(debounceMs: Long = 150): PreviewController {
        assertTrue("build the host first (./check.sh)", Files.isExecutable(hostExe))
        val host = DesignerHost(listOf(hostExe.toString())).also { closeables += it }
        return PreviewController(host, debounceMs) { results.put(it) }.also { closeables += it }
    }

    private fun input(sample: String, file: String = "MainWindow.xaml", text: String? = null): PreviewInput {
        val dir = root.resolve("samples/$sample")
        val dll = dir.resolve("bin/librewpf/Debug/net10.0-windows/$sample.dll")
        assertTrue("build the sample first (./check.sh): $dll", Files.exists(dll))
        return PreviewInput(file, text ?: dir.resolve(file).readText(), dir.resolve("App.xaml").readText(), dll.toString())
    }

    private fun next(): PreviewResult = results.poll(60, TimeUnit.SECONDS) ?: throw AssertionError("no preview result within 60 s")

    @Test
    fun rapidEditsAreCoalescedIntoOneRender() {
        val c = controller(debounceMs = 200)
        val base = input("Hello")
        repeat(10) { i -> c.submit(base.copy(text = base.text.replace("Hello, WPF on Mac", "Edit $i"))) }

        val r = next()

        assertEquals(10L, r.version)
        assertNotNull(r.image)
        assertFalse(r.stale)
        assertEquals(null, results.poll(1, TimeUnit.SECONDS))
    }

    @Test
    fun errorsComeBackWithTheLastGoodImage() {
        val c = controller()
        val good = input("Hello")
        c.submit(good)
        val first = next()
        c.submit(good.copy(text = good.text.replace("<TextBlock Text", "<TextBlock <Text")))

        val r = next()

        assertTrue(r.stale)
        assertEquals(first.image!!.width, r.image!!.width)
        assertEquals(5, r.diagnostics.single { it.severity == "Error" }.line)
    }

    @Test
    fun designSizeOverridesTheXaml() {
        val c = controller()
        c.submit(input("Hello").copy(designWidth = 1024, designHeight = 768))
        val img = next().image!!
        assertEquals(1024 to 768, img.width to img.height)
    }

    @Test
    fun updateLatencyIsUnder500Milliseconds() {
        val report = StringBuilder("# Designer update latency\n\nEdit → decoded preview image, debounce 150 ms included, warm host, ")
            .append("Apple M4 Pro, LibreWPF 0.1.0-preview.69. Median and 90th percentile of 15 edits.\n\n")
            .append("| Sample | Median ms | p90 ms | Host render ms (median) |\n| --- | --- | --- | --- |\n")
        val medians = mutableListOf<Long>()
        for (sample in listOf("Hello", "Layouts", "Mvvm", "Styles", "DataGridUserControl")) {
            val c = controller()
            val base = input(sample)
            c.submit(base)
            next() // cold start: process launch, JIT, project load
            val latencies = mutableListOf<Long>()
            val renders = mutableListOf<Double>()
            repeat(15) { i ->
                // a realistic edit: change the window title
                c.submit(base.copy(text = base.text.replaceFirst(Regex("Title=\"[^\"]*\""), "Title=\"Edit $i\"")))
                val r = next()
                assertFalse("$sample edit $i: ${r.diagnostics}", r.stale)
                latencies += r.latencyMs
                renders += r.renderMs
            }
            latencies.sort(); renders.sort()
            val median = latencies[latencies.size / 2]
            medians += median
            report.append("| $sample | $median | ${latencies[(latencies.size * 9) / 10]} | ${renders[renders.size / 2].toInt()} |\n")
        }
        Path.of("build/reports").also { Files.createDirectories(it) }.resolve("designer-latency.md").writeText(report.toString())
        println(report)
        assertTrue("median latencies $medians must be under 500 ms", medians.all { it < 500 })
    }
}
