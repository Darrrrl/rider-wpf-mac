package dev.riderwpfmac.designer

import com.google.gson.JsonArray
import com.google.gson.JsonObject
import java.awt.image.BufferedImage
import java.io.ByteArrayInputStream
import java.util.Base64
import java.util.concurrent.Executors
import java.util.concurrent.ScheduledFuture
import java.util.concurrent.TimeUnit
import java.util.concurrent.atomic.AtomicLong
import javax.imageio.ImageIO

/** What the preview needs from the IDE: the document's current (unsaved) text and its project context. */
data class PreviewInput(
    val primaryFileName: String,
    val text: String,
    val appXaml: String?,
    val assemblyPath: String?,
    val designWidth: Int? = null,
    val designHeight: Int? = null,
    /** Document modification stamp the text was taken at; edits are only applied to that exact text. */
    val stamp: Long = 0,
)

data class HostDiagnostic(val severity: String, val message: String, val line: Int, val column: Int)

data class PreviewResult(
    val version: Long,
    val image: BufferedImage?,
    val stale: Boolean,
    val diagnostics: List<HostDiagnostic>,
    val tree: JsonObject?,
    val renderMs: Double,
    /** From the last edit to the decoded image, including the debounce delay. */
    val latencyMs: Long,
    val hostError: String? = null,
    val input: PreviewInput? = null,
) {
    val root: TreeNode? by lazy { tree?.let(DesignTree::parse) }
}

/**
 * Debounced preview pipeline, IDE-free: edits are coalesced for [debounceMs], then rendered by the host on one worker
 * thread. Results of renders that were overtaken by a newer edit are dropped.
 */
class PreviewController(
    private val host: DesignerHost,
    private val debounceMs: Long = 150,
    private val onResult: (PreviewResult) -> Unit,
) : AutoCloseable {
    private val worker = Executors.newSingleThreadScheduledExecutor { r -> Thread(r, "wpf-designer-preview").apply { isDaemon = true } }
    private val versions = AtomicLong()
    private var pending: ScheduledFuture<*>? = null
    private var openedFile: String? = null

    @Synchronized
    fun submit(input: PreviewInput) {
        val changedAt = System.nanoTime()
        val version = versions.incrementAndGet()
        pending?.cancel(false)
        pending = worker.schedule({ render(input, version, changedAt) }, debounceMs, TimeUnit.MILLISECONDS)
    }

    /** Leaves a disabled host's error state and renders [input] again. */
    fun restart(input: PreviewInput) {
        worker.execute { host.reset(); openedFile = null }
        submit(input)
    }

    private fun render(input: PreviewInput, version: Long, changedAt: Long) {
        if (version != versions.get()) return
        val result = try {
            val snapshot = snapshot(input, version)
            // a new file gets a fresh session (its own last good frame); edits of the same file are updates
            val state = if (openedFile == input.primaryFileName) host.update(snapshot) else host.open(snapshot)
            openedFile = input.primaryFileName
            parse(state, version, changedAt).copy(input = input)
        } catch (e: HostDisabledException) {
            openedFile = null
            PreviewResult(version, null, true, emptyList(), null, 0.0, elapsed(changedAt), e.message, input)
        }
        if (version == versions.get()) onResult(result)
    }

    override fun close() {
        worker.shutdownNow()
    }

    companion object {
        fun snapshot(input: PreviewInput, version: Long) = JsonObject().apply {
            addProperty("version", version)
            addProperty("primaryFileName", input.primaryFileName)
            input.assemblyPath?.let { addProperty("projectAssemblyPath", it) }
            input.designWidth?.let { addProperty("designWidth", it) }
            input.designHeight?.let { addProperty("designHeight", it) }
            add("files", JsonArray().apply {
                add(file(input.primaryFileName, "Source", input.text))
                input.appXaml?.let { add(file("App.xaml", "AppXaml", it)) }
            })
        }

        private fun file(name: String, kind: String, text: String) = JsonObject().apply {
            addProperty("fileName", name); addProperty("kind", kind); addProperty("text", text)
        }

        fun parse(state: JsonObject, version: Long, changedAt: Long): PreviewResult {
            val render = state.get("render")?.takeIf { it.isJsonObject }?.asJsonObject
            val image = render?.get("data")?.asString?.let { ImageIO.read(ByteArrayInputStream(Base64.getDecoder().decode(it))) }
            val diagnostics = state.getAsJsonArray("diagnostics")?.map {
                val d = it.asJsonObject
                HostDiagnostic(d.get("severity").asString, d.get("message").asString, d.get("line")?.asInt ?: 0, d.get("column")?.asInt ?: 0)
            } ?: emptyList()
            return PreviewResult(
                version, image, render?.get("stale")?.asBoolean ?: true, diagnostics,
                state.get("tree")?.takeIf { it.isJsonObject }?.asJsonObject,
                render?.get("renderMs")?.asDouble ?: 0.0, elapsed(changedAt),
            )
        }

        private fun elapsed(since: Long) = (System.nanoTime() - since) / 1_000_000
    }
}
