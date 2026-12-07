package dev.riderwpfmac.designer

import org.junit.Assert.assertEquals
import org.junit.Test

class SnapTest {
    private val sibling = Snap.Box(100.0, 50.0, 80.0, 20.0)

    @Test
    fun snapsLeftEdgeToASiblingWithinThreshold() {
        val r = Snap.move(Snap.Box(10.0, 200.0, 40.0, 20.0), dx = 87.0, dy = 0.0, targets = listOf(sibling))
        assertEquals(90.0, r.dx, 1e-9) // 10 + 87 = 97 → 100
        assertEquals(listOf(Snap.Guide(true, 100.0)), r.guides)
    }

    @Test
    fun snapsCentersAndTakesTheClosestLine() {
        // top 43 (7 from 50), centre 58 (2 from 60), bottom 73 (3 from 70): the centre wins
        val r = Snap.move(Snap.Box(300.0, 200.0, 40.0, 30.0), dx = 0.0, dy = -157.0, targets = listOf(sibling))
        assertEquals(-155.0, r.dy, 1e-9)
        assertEquals(Snap.Guide(false, 60.0), r.guides.single())
    }

    @Test
    fun noSnapBeyondThreshold() {
        // edges 50, 70, 90: the nearest line (100) is 10 away
        val r = Snap.move(Snap.Box(10.0, 200.0, 40.0, 20.0), dx = 40.0, dy = 3.0, targets = listOf(sibling))
        assertEquals(40.0 to 3.0, r.dx to r.dy)
        assertEquals(emptyList<Snap.Guide>(), r.guides)
    }

    @Test
    fun handlesMapToEdges() {
        assertEquals(listOf(0.0, 0.0, 5.0, 7.0), Snap.handleDeltas("se", 5.0, 7.0))
        assertEquals(listOf(5.0, 7.0, 0.0, 0.0), Snap.handleDeltas("nw", 5.0, 7.0))
        assertEquals(listOf(0.0, 7.0, 0.0, 0.0), Snap.handleDeltas("n", 5.0, 7.0))
    }
}
