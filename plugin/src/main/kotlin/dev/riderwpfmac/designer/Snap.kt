package dev.riderwpfmac.designer

import kotlin.math.abs

/** Snap lines for dragging: align the moved rectangle's edges or centre with its siblings and its parent. */
object Snap {
    data class Box(val x: Double, val y: Double, val w: Double, val h: Double) {
        fun xs() = listOf(x, x + w / 2, x + w)
        fun ys() = listOf(y, y + h / 2, y + h)
    }

    /** A guide line to draw: vertical at x = [at], or horizontal at y = [at] (surface coordinates). */
    data class Guide(val vertical: Boolean, val at: Double)

    data class Result(val dx: Double, val dy: Double, val guides: List<Guide>)

    fun move(moving: Box, dx: Double, dy: Double, targets: List<Box>, threshold: Double = 5.0): Result {
        val (sx, gx) = axis(moving.xs().map { it + dx }, targets.flatMap { it.xs() }, threshold)
        val (sy, gy) = axis(moving.ys().map { it + dy }, targets.flatMap { it.ys() }, threshold)
        return Result(dx + sx, dy + sy, listOfNotNull(gx?.let { Guide(true, it) }, gy?.let { Guide(false, it) }))
    }

    /** The smallest correction within [threshold] that puts one of [edges] on one of [lines], and that line. */
    private fun axis(edges: List<Double>, lines: List<Double>, threshold: Double): Pair<Double, Double?> {
        var best: Pair<Double, Double?> = 0.0 to null
        for (e in edges) for (l in lines) {
            val d = l - e
            if (abs(d) <= threshold && (best.second == null || abs(d) < abs(best.first))) best = d to l
        }
        return best
    }

    fun box(n: TreeNode) = Box(n.x, n.y, n.width, n.height)

    /** Edge deltas (left, top, right, bottom) of a resize handle: n, s, e, w, ne, nw, se, sw. */
    fun handleDeltas(handle: String, dx: Double, dy: Double) = listOf(
        if ('w' in handle) dx else 0.0,
        if ('n' in handle) dy else 0.0,
        if ('e' in handle) dx else 0.0,
        if ('s' in handle) dy else 0.0,
    )
}
