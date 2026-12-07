package dev.riderwpfmac.designer

import org.junit.Assert.assertEquals
import org.junit.Test

class ZoomTest {
    @Test
    fun stepsInAndOutAndClamp() {
        assertEquals(1.25, Zoom.zoomIn(1.0), 1e-9)
        assertEquals(0.75, Zoom.zoomOut(1.0), 1e-9)
        assertEquals(1.0, Zoom.zoomIn(0.8), 1e-9) // from a fit scale to the next step
        assertEquals(4.0, Zoom.zoomIn(4.0), 1e-9)
        assertEquals(0.25, Zoom.zoomOut(0.25), 1e-9)
    }

    @Test
    fun fitNeverEnlargesAndKeepsTheMargin() {
        assertEquals(1.0, Zoom.fit(400, 200, 1000, 1000), 1e-9)
        assertEquals((500 - 32) / 800.0, Zoom.fit(800, 450, 500, 1000), 1e-9)
        assertEquals((300 - 32) / 600.0, Zoom.fit(400, 600, 1000, 300), 1e-9)
        assertEquals(1.0, Zoom.fit(400, 200, 0, 0), 1e-9) // view not laid out yet
    }
}
