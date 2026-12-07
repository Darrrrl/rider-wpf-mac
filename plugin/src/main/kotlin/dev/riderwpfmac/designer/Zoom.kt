package dev.riderwpfmac.designer

/** Zoom steps and fit-to-view, kept free of Swing for tests. */
object Zoom {
    val steps = listOf(0.25, 0.33, 0.5, 0.67, 0.75, 1.0, 1.25, 1.5, 2.0, 3.0, 4.0)

    fun zoomIn(current: Double) = steps.firstOrNull { it > current + 1e-6 } ?: steps.last()
    fun zoomOut(current: Double) = steps.lastOrNull { it < current - 1e-6 } ?: steps.first()

    /** Largest scale (at most 100%) at which an image fits the view with [margin] pixels around it. */
    fun fit(imageW: Int, imageH: Int, viewW: Int, viewH: Int, margin: Int = 16): Double {
        if (imageW <= 0 || imageH <= 0 || viewW <= 2 * margin || viewH <= 2 * margin) return 1.0
        return minOf(1.0, (viewW - 2.0 * margin) / imageW, (viewH - 2.0 * margin) / imageH)
    }

    /** Design-time sizes offered in the toolbar; null = the size from the XAML (Width/Height or d:DesignWidth/Height). */
    val designSizes: List<Pair<Int, Int>?> = listOf(null, 800 to 600, 1024 to 768, 1280 to 720, 1920 to 1080, 390 to 844)

    fun label(size: Pair<Int, Int>?) = size?.let { "${it.first} × ${it.second}" } ?: "Size from XAML"
}
