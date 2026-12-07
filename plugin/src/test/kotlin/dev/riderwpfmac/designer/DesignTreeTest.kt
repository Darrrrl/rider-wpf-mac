package dev.riderwpfmac.designer

import org.junit.Assert.assertEquals
import org.junit.Assert.assertNull
import org.junit.Test

class DesignTreeTest {
    //  1 <Window ...>                 (0,0 400x300)
    //  2   <Grid>                     (0,0 400x300)
    //  3     <Button A/>              (10,10 100x20)
    //  4     <Border>                 (10,10 200x200)  drawn after Button, so on top
    //  5       <TextBlock/>           (20,20 50x10)
    //  6     </Border>
    //  7   </Grid>
    //  8 </Window>
    private fun n(id: String, type: String, line: Int, col: Int, endLine: Int, endCol: Int, x: Double, y: Double, w: Double, h: Double, vararg c: TreeNode) =
        TreeNode(id, null, type, line, col, endLine, endCol, x, y, w, h, c.toList())

    private val tree = n("0", "Window", 1, 2, 8, 10, 0.0, 0.0, 400.0, 300.0,
        n("0,0", "Grid", 2, 6, 7, 12, 0.0, 0.0, 400.0, 300.0,
            n("0,0,0", "Button", 3, 10, 3, 20, 10.0, 10.0, 100.0, 20.0),
            n("0,0,1", "Border", 4, 10, 6, 18, 10.0, 10.0, 200.0, 200.0,
                n("0,0,1,0", "TextBlock", 5, 14, 5, 27, 20.0, 20.0, 50.0, 10.0))))

    @Test
    fun hitTestPicksTheDeepestTopmostElement() {
        assertEquals("TextBlock", DesignTree.hitTest(tree, 25.0, 25.0)?.type)
        assertEquals("Border", DesignTree.hitTest(tree, 15.0, 15.0)?.type) // Border covers Button
        assertEquals("Grid", DesignTree.hitTest(tree, 300.0, 250.0)?.type)
        assertNull(DesignTree.hitTest(tree, 500.0, 500.0))
    }

    @Test
    fun caretSelectsTheInnermostElementAroundIt() {
        assertEquals("Button", DesignTree.atCaret(tree, 3, 9)?.type) // on '<'
        assertEquals("Button", DesignTree.atCaret(tree, 3, 19)?.type)
        assertEquals("Grid", DesignTree.atCaret(tree, 3, 20)?.type) // just after "/>"
        assertEquals("TextBlock", DesignTree.atCaret(tree, 5, 15)?.type)
        assertEquals("Border", DesignTree.atCaret(tree, 6, 5)?.type) // inside </Border>
        assertEquals("Window", DesignTree.atCaret(tree, 1, 1)?.type)
        assertNull(DesignTree.atCaret(tree, 8, 10))
    }

    @Test
    fun findsById() = assertEquals("TextBlock", DesignTree.find(tree, "0,0,1,0")?.type)
}
