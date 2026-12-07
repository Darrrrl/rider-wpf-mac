package dev.riderwpfmac.designer

import com.google.gson.JsonObject

/** An element of the rendered document: source range (1-based; start = element name) and bounds in surface pixels. */
data class TreeNode(
    val id: String, val name: String?, val type: String,
    val line: Int, val column: Int, val endLine: Int, val endColumn: Int,
    val x: Double, val y: Double, val width: Double, val height: Double,
    val children: List<TreeNode>,
) {
    fun contains(px: Double, py: Double) = px >= x && py >= y && px < x + width && py < y + height
    val label get() = if (name != null) "$type \"$name\"" else type
}

object DesignTree {
    fun parse(json: JsonObject): TreeNode = TreeNode(
        json.get("id").asString,
        json.get("name")?.takeIf { !it.isJsonNull }?.asString,
        json.get("type").asString,
        json.get("line").asInt, json.get("column").asInt,
        json.get("endLine")?.asInt ?: 0, json.get("endColumn")?.asInt ?: 0,
        json.get("x").asDouble, json.get("y").asDouble, json.get("width").asDouble, json.get("height").asDouble,
        json.getAsJsonArray("children").map { parse(it.asJsonObject) },
    )

    /** The deepest element under the point; later siblings are drawn on top, so they win. */
    fun hitTest(node: TreeNode, px: Double, py: Double): TreeNode? {
        if (!node.contains(px, py) && node.id != "0") return null
        for (child in node.children.asReversed()) hitTest(child, px, py)?.let { return it }
        return node.takeIf { it.contains(px, py) }
    }

    /** The innermost element whose source range (from its '<' to its end) contains the caret (1-based line/column). */
    fun atCaret(node: TreeNode, line: Int, column: Int): TreeNode? {
        val pos = line to column
        val start = node.line to node.column - 1
        val end = node.endLine to node.endColumn
        if (node.endLine == 0 || before(pos, start) || !before(pos, end)) return null
        return node.children.firstNotNullOfOrNull { atCaret(it, line, column) } ?: node
    }

    fun find(node: TreeNode, id: String): TreeNode? = if (node.id == id) node else node.children.firstNotNullOfOrNull { find(it, id) }

    private fun before(a: Pair<Int, Int>, b: Pair<Int, Int>) = a.first < b.first || (a.first == b.first && a.second < b.second)
}
