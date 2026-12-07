package dev.riderwpfmac.designer

import com.google.gson.JsonArray
import com.google.gson.JsonObject

/** Requests for the host's designer gestures ("design/..." methods); shared by the tool window and tests so both send the same shapes. */
object Gestures {
    data class Request(val method: String, val params: JsonObject, val label: String)

    private fun json(build: JsonObject.() -> Unit) = JsonObject().apply(build)
    private fun ids(ids: List<String>) = JsonArray().also { a -> ids.forEach(a::add) }

    fun move(ids: List<String>, dx: Double, dy: Double) =
        Request("design/move", json { add("ids", ids(ids)); addProperty("dx", dx); addProperty("dy", dy) }, "Move")

    fun resize(id: String, left: Double, top: Double, right: Double, bottom: Double) = Request("design/resize", json {
        addProperty("id", id); addProperty("left", left); addProperty("top", top); addProperty("right", right); addProperty("bottom", bottom)
    }, "Resize")

    fun delete(ids: List<String>) = Request("design/delete", json { add("ids", ids(ids)) }, "Delete")

    fun add(toolboxItem: String, x: Double, y: Double) =
        Request("design/add-element", json { addProperty("name", toolboxItem); addProperty("x", x); addProperty("y", y) }, "Add $toolboxItem")

    fun paste(targetId: String, xaml: String) = Request("design/paste", json { addProperty("targetId", targetId); addProperty("xaml", xaml) }, "Paste")

    fun gridSplit(gridId: String, kind: String, offset: Double) =
        Request("design/grid-split", json { addProperty("id", gridId); addProperty("kind", kind); addProperty("offset", offset) }, "Split Grid ${kind.replaceFirstChar(Char::uppercase)}")

    fun gridDelete(gridId: String, kind: String, index: Int) =
        Request("design/grid-delete", json { addProperty("id", gridId); addProperty("kind", kind); addProperty("index", index) }, "Delete Grid ${kind.replaceFirstChar(Char::uppercase)}")

    fun copy(ids: List<String>) = json { add("ids", ids(ids)) }

    fun defaultEvent(id: String, codeBehind: String) = json { addProperty("id", id); addProperty("codeBehind", codeBehind) }
}
