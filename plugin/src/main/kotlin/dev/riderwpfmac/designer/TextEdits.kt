package dev.riderwpfmac.designer

import com.google.gson.JsonArray

/** Text edits from xaml-edit (UTF-16 offsets into the text they were computed for). */
data class TextEdit(val offset: Int, val length: Int, val text: String)

object TextEdits {
    /** Sorted from the end of the document, so applying one does not shift the next. */
    fun parse(edits: JsonArray): List<TextEdit> =
        edits.map { it.asJsonObject }.map { TextEdit(it.get("offset").asInt, it.get("length").asInt, it.get("text").asString) }
            .sortedByDescending { it.offset }

    fun apply(text: String, edits: List<TextEdit>): String =
        edits.fold(StringBuilder(text)) { sb, e -> sb.replace(e.offset, e.offset + e.length, e.text) }.toString()
}
