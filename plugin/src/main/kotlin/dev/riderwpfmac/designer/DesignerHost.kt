package dev.riderwpfmac.designer

import com.google.gson.JsonElement
import com.google.gson.JsonObject
import com.google.gson.JsonParser
import java.io.BufferedReader
import java.io.BufferedWriter
import java.io.IOException
import java.util.concurrent.CompletableFuture
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.ExecutionException
import java.util.concurrent.TimeUnit
import java.util.concurrent.TimeoutException
import java.util.concurrent.atomic.AtomicInteger

class HostDisabledException(message: String) : Exception(message)

/**
 * Client for the designer host process (host/Host): line-delimited JSON-RPC over stdin/stdout. IDE-free so it can be
 * tested against the real host. Calls are blocking and serialized; use it from a background thread.
 *
 * Failure handling follows DDP: a crash, hang or exit restarts the host and replays the request once. A second crash
 * on the same request disables the host until [reset], so a document that kills the host cannot loop. A
 * `restartRequired` result (the project was rebuilt) restarts the host and replays the request.
 */
class DesignerHost(
    private val command: List<String>,
    private val listener: (State, String?) -> Unit = { _, _ -> },
    private val timeoutMs: Long = 30_000,
    private val stderrLog: java.io.File? = null,
) : AutoCloseable {
    enum class State { Stopped, Running, Restarting, Disabled }

    @Volatile var state = State.Stopped
        private set

    private var process: Process? = null
    private var writer: BufferedWriter? = null
    private val pending = ConcurrentHashMap<Int, CompletableFuture<JsonElement>>()
    private val nextId = AtomicInteger()

    val processId: Long? get() = process?.takeIf { it.isAlive }?.pid()

    @Synchronized fun open(snapshot: JsonObject): JsonObject = request("session/open", snapshot)

    @Synchronized fun update(snapshot: JsonObject): JsonObject = request("session/update", snapshot)

    @Synchronized fun ping(): Boolean = runCatching { call("ping", null) }.isSuccess

    /** A plain request on the running host (no replay); for queries and edits about the current document. */
    @Synchronized fun invoke(method: String, params: JsonObject): JsonElement {
        if (state == State.Disabled) throw HostDisabledException("The designer host is disabled after repeated crashes.")
        return try {
            call(method, params)
        } catch (e: HostFailure) {
            throw IllegalStateException(e.message, e)
        }
    }

    /** Leave the Disabled state, e.g. after the user fixed the document. */
    @Synchronized fun reset() {
        stop()
        state = State.Stopped
    }

    @Synchronized override fun close() {
        process?.let { p ->
            runCatching { call("shutdown", null) }
            if (!p.waitFor(3, TimeUnit.SECONDS)) p.destroyForcibly()
        }
        stop()
        state = State.Stopped
    }

    private fun request(method: String, snapshot: JsonObject): JsonObject {
        if (state == State.Disabled) throw HostDisabledException("The designer host is disabled after repeated crashes.")
        var crashes = 0
        var restarted = false
        if (process?.isAlive == false) {
            // died while idle: counts as this request's first crash
            crashes = 1
            restart("The designer host exited (code ${process?.exitValue()}); restarting.")
            restarted = true
        }
        while (true) {
            try {
                // after a restart the new process has no document yet, so the request becomes an open
                val m = if (restarted || process == null) "session/open" else method
                val result = call(m, snapshot).asJsonObject
                if (result.get("restartRequired")?.asBoolean == true && !restarted) {
                    restart("The project was rebuilt; restarting the designer host.")
                    restarted = true
                    continue
                }
                return result
            } catch (e: HostFailure) {
                if (++crashes >= 2) {
                    stop()
                    state = State.Disabled
                    listener(State.Disabled, "The designer host crashed twice on this document: ${e.message}")
                    throw HostDisabledException(e.message ?: "host crashed")
                }
                restart("The designer host stopped (${e.message}); restarting.")
                restarted = true
            }
        }
    }

    private class HostFailure(message: String) : Exception(message)

    private fun call(method: String, params: JsonElement?): JsonElement {
        ensureStarted()
        val id = nextId.incrementAndGet()
        val future = CompletableFuture<JsonElement>()
        pending[id] = future
        val message = JsonObject().apply {
            addProperty("jsonrpc", "2.0")
            addProperty("id", id)
            addProperty("method", method)
            params?.let { add("params", it) }
        }
        try {
            writer!!.apply { write(message.toString()); newLine(); flush() }
            return future.get(timeoutMs, TimeUnit.MILLISECONDS)
        } catch (e: IOException) {
            throw HostFailure("cannot write to host: ${e.message}")
        } catch (e: TimeoutException) {
            process?.destroyForcibly()
            throw HostFailure("no answer to $method within ${timeoutMs / 1000} s")
        } catch (e: ExecutionException) {
            throw (e.cause as? HostFailure) ?: RuntimeException(e.cause)
        } finally {
            pending.remove(id)
        }
    }

    private fun ensureStarted() {
        if (process?.isAlive == true) return
        val p = try {
            ProcessBuilder(command)
                .redirectError(stderrLog?.let { ProcessBuilder.Redirect.appendTo(it) } ?: ProcessBuilder.Redirect.DISCARD)
                .start()
        } catch (e: IOException) {
            throw HostFailure("cannot start ${command.first()}: ${e.message}")
        }
        process = p
        writer = p.outputStream.bufferedWriter()
        val reader = p.inputStream.bufferedReader()
        Thread({ readLoop(p, reader) }, "designer-host-reader").apply { isDaemon = true }.start()
        state = State.Running
        call("initialize", null)
    }

    private fun readLoop(p: Process, reader: BufferedReader) {
        try {
            reader.forEachLine { line ->
                val msg = runCatching { JsonParser.parseString(line).asJsonObject }.getOrNull() ?: return@forEachLine
                val future = pending[msg.get("id")?.asInt ?: return@forEachLine] ?: return@forEachLine
                val error = msg.getAsJsonObject("error")
                if (error != null) future.completeExceptionally(RuntimeException(error.get("message")?.asString))
                else future.complete(msg.get("result"))
            }
        } catch (_: IOException) {
        }
        val code = runCatching { p.waitFor(); p.exitValue() }.getOrDefault(-1)
        pending.values.forEach { it.completeExceptionally(HostFailure("host exited with code $code")) }
    }

    private fun restart(reason: String) {
        state = State.Restarting
        listener(State.Restarting, reason)
        stop()
    }

    private fun stop() {
        process?.let { if (it.isAlive) it.destroyForcibly() }
        process = null
        writer = null
    }
}
