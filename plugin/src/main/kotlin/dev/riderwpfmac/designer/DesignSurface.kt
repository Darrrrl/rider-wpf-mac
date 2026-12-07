package dev.riderwpfmac.designer

import com.intellij.openapi.ui.JBPopupMenu
import com.intellij.ui.JBColor
import java.awt.BasicStroke
import java.awt.Color
import java.awt.Dimension
import java.awt.Graphics
import java.awt.Graphics2D
import java.awt.RenderingHints
import java.awt.datatransfer.DataFlavor
import java.awt.event.KeyAdapter
import java.awt.event.KeyEvent
import java.awt.event.MouseAdapter
import java.awt.event.MouseEvent
import java.awt.image.BufferedImage
import javax.swing.JMenuItem
import javax.swing.JPanel
import javax.swing.TransferHandler
import kotlin.math.abs

/**
 * The rendered page with designer gestures: click/Shift-click selection, drag to move (with snap lines), handles to
 * resize, arrows to nudge, Delete/Copy/Paste, a context menu with Grid row/column commands, toolbox drops and
 * double-click for the default event handler. Gestures are sent to [Actions]; the surface itself never edits text.
 */
class DesignSurface(private val actions: Actions) : JPanel() {
    interface Actions {
        fun selectionChanged(nodes: List<TreeNode>, navigate: Boolean)
        fun move(ids: List<String>, dx: Double, dy: Double)
        fun resize(id: String, left: Double, top: Double, right: Double, bottom: Double)
        fun delete(ids: List<String>)
        fun copy(ids: List<String>)
        fun paste(targetId: String)
        fun drop(toolboxItem: String, x: Double, y: Double)
        fun gridSplit(gridId: String, kind: String, offset: Double)
        fun gridDelete(gridId: String, kind: String, index: Int)
        fun defaultEvent(node: TreeNode)
        fun scale(): Double
    }

    var image: BufferedImage? = null
    var stale = false
    var root: TreeNode? = null
    var selection: List<TreeNode> = emptyList()
        private set

    private var drag: Drag? = null
    private var guides: List<Snap.Guide> = emptyList()

    private sealed class Drag(val startX: Int, val startY: Int) {
        var dx = 0.0
        var dy = 0.0
        class Move(x: Int, y: Int) : Drag(x, y)
        class Resize(x: Int, y: Int, val handle: String) : Drag(x, y)
    }

    init {
        isFocusable = true
        val mouse = object : MouseAdapter() {
            override fun mousePressed(e: MouseEvent) = pressed(e)
            override fun mouseDragged(e: MouseEvent) = dragged(e)
            override fun mouseReleased(e: MouseEvent) = released(e)
        }
        addMouseListener(mouse)
        addMouseMotionListener(mouse)
        addKeyListener(object : KeyAdapter() {
            override fun keyPressed(e: KeyEvent) = key(e)
        })
        transferHandler = object : TransferHandler() {
            override fun canImport(support: TransferSupport) = support.isDataFlavorSupported(DataFlavor.stringFlavor)
            override fun importData(support: TransferSupport): Boolean {
                val data = support.transferable.getTransferData(DataFlavor.stringFlavor) as? String ?: return false
                if (!data.startsWith(TOOLBOX_PREFIX)) return false
                val p = support.dropLocation.dropPoint
                val (x, y) = toSurface(p.x, p.y)
                actions.drop(data.removePrefix(TOOLBOX_PREFIX), x, y)
                return true
            }
        }
    }

    // ------------------------------------------------------------ coordinates

    private fun origin(): Pair<Int, Int> {
        val img = image ?: return MARGIN to MARGIN
        return maxOf(MARGIN, (width - (img.width * actions.scale()).toInt()) / 2) to MARGIN
    }

    private fun toSurface(px: Int, py: Int): Pair<Double, Double> {
        val (x0, y0) = origin()
        return (px - x0) / actions.scale() to (py - y0) / actions.scale()
    }

    private fun toScreen(n: TreeNode, dx: Double = 0.0, dy: Double = 0.0, grow: List<Double> = listOf(0.0, 0.0, 0.0, 0.0)): java.awt.Rectangle {
        val (x0, y0) = origin()
        val s = actions.scale()
        val x = n.x + dx + grow[0]
        val y = n.y + dy + grow[1]
        val w = maxOf(1.0, n.width - grow[0] + grow[2])
        val h = maxOf(1.0, n.height - grow[1] + grow[3])
        return java.awt.Rectangle(x0 + (x * s).toInt(), y0 + (y * s).toInt(), maxOf(1, (w * s).toInt()), maxOf(1, (h * s).toInt()))
    }

    private fun handles(n: TreeNode): Map<String, java.awt.Rectangle> {
        val r = toScreen(n)
        val xs = mapOf('w' to r.x, 'c' to r.x + r.width / 2, 'e' to r.x + r.width)
        val ys = mapOf('n' to r.y, 'c' to r.y + r.height / 2, 's' to r.y + r.height)
        return listOf("nw", "n", "ne", "e", "se", "s", "sw", "w").associateWith { h ->
            val hx = xs[if (h.contains('w')) 'w' else if (h.contains('e')) 'e' else 'c']!!
            val hy = ys[if (h.contains('n')) 'n' else if (h.contains('s')) 's' else 'c']!!
            java.awt.Rectangle(hx - HANDLE / 2, hy - HANDLE / 2, HANDLE, HANDLE)
        }
    }

    // ------------------------------------------------------------ selection

    fun select(nodes: List<TreeNode>, navigate: Boolean = false) {
        selection = nodes
        actions.selectionChanged(nodes, navigate)
        repaint()
    }

    /** After a re-render: keep the selection by id where the elements still exist. */
    fun refresh(tree: TreeNode?) {
        root = tree
        selection = tree?.let { t -> selection.mapNotNull { DesignTree.find(t, it.id) } } ?: emptyList()
        revalidate()
        repaint()
    }

    private fun parentOf(n: TreeNode) = root?.let { r -> n.id.substringBeforeLast(',', "").takeIf { it.isNotEmpty() }?.let { DesignTree.find(r, it) } }

    // ------------------------------------------------------------ mouse

    private fun pressed(e: MouseEvent) {
        requestFocusInWindow()
        val tree = root ?: return
        if (e.isPopupTrigger) return popup(e)
        selection.singleOrNull()?.let { s ->
            handles(s).entries.firstOrNull { it.value.contains(e.point) }?.let { if (s.id != "0" || it.key in setOf("e", "s", "se")) { drag = Drag.Resize(e.x, e.y, it.key); return } }
        }
        val (x, y) = toSurface(e.x, e.y)
        val hit = DesignTree.hitTest(tree, x, y) ?: return
        if (e.clickCount == 2) return actions.defaultEvent(hit)
        when {
            e.isShiftDown || e.isMetaDown && !e.isPopupTrigger ->
                select(if (selection.any { it.id == hit.id }) selection.filter { it.id != hit.id } else selection + hit)
            selection.none { it.id == hit.id } -> select(listOf(hit), navigate = true)
        }
        if (selection.any { it.id == hit.id } && hit.id != "0") drag = Drag.Move(e.x, e.y)
    }

    private fun dragged(e: MouseEvent) {
        val d = drag ?: return
        val s = actions.scale()
        val rawDx = (e.x - d.startX) / s
        val rawDy = (e.y - d.startY) / s
        if (d is Drag.Move && selection.size == 1) {
            val n = selection.single()
            val parent = parentOf(n)
            val targets = (parent?.children.orEmpty().filter { it.id != n.id } + listOfNotNull(parent)).map(Snap::box)
            val snapped = Snap.move(Snap.box(n), rawDx, rawDy, targets)
            d.dx = snapped.dx; d.dy = snapped.dy; guides = snapped.guides
        } else {
            d.dx = rawDx; d.dy = rawDy; guides = emptyList()
        }
        repaint()
    }

    private fun released(e: MouseEvent) {
        if (e.isPopupTrigger) return popup(e)
        val d = drag ?: return
        drag = null
        guides = emptyList()
        repaint()
        if (abs(d.dx) < 1 && abs(d.dy) < 1) return
        when (d) {
            is Drag.Move -> actions.move(selection.map { it.id }, Math.round(d.dx).toDouble(), Math.round(d.dy).toDouble())
            is Drag.Resize -> {
                val (l, t, r, b) = Snap.handleDeltas(d.handle, Math.round(d.dx).toDouble(), Math.round(d.dy).toDouble())
                actions.resize(selection.single().id, l, t, r, b)
            }
        }
    }

    // ------------------------------------------------------------ keyboard and context menu

    private fun key(e: KeyEvent) {
        val ids = selection.map { it.id }.filter { it != "0" }
        val shortcut = e.isMetaDown || e.isControlDown
        when {
            e.keyCode == KeyEvent.VK_DELETE || e.keyCode == KeyEvent.VK_BACK_SPACE -> if (ids.isNotEmpty()) actions.delete(ids)
            shortcut && e.keyCode == KeyEvent.VK_C -> if (ids.isNotEmpty()) actions.copy(ids)
            shortcut && e.keyCode == KeyEvent.VK_V -> selection.lastOrNull()?.let { actions.paste(it.id) }
            e.keyCode == KeyEvent.VK_ESCAPE -> select(emptyList())
            ids.isNotEmpty() && e.keyCode in NUDGE -> {
                val step = if (e.isShiftDown) 10.0 else 1.0
                val (dx, dy) = when (e.keyCode) { KeyEvent.VK_LEFT -> -step to 0.0; KeyEvent.VK_RIGHT -> step to 0.0; KeyEvent.VK_UP -> 0.0 to -step; else -> 0.0 to step }
                actions.move(ids, dx, dy)
            }
            else -> return
        }
        e.consume()
    }

    private fun popup(e: MouseEvent) {
        val tree = root ?: return
        val (x, y) = toSurface(e.x, e.y)
        val hit = DesignTree.hitTest(tree, x, y) ?: return
        if (selection.none { it.id == hit.id }) select(listOf(hit))
        val ids = selection.map { it.id }.filter { it != "0" }
        val menu = JBPopupMenu()
        fun item(text: String, enabled: Boolean = true, run: () -> Unit) = menu.add(JMenuItem(text).apply { isEnabled = enabled; addActionListener { run() } })
        item("Copy", ids.isNotEmpty()) { actions.copy(ids) }
        item("Paste") { actions.paste(hit.id) }
        item("Delete", ids.isNotEmpty()) { actions.delete(ids) }
        // Grid commands for the grid under the cursor (the hit element itself or its parent)
        val grid = generateSequence(hit) { parentOf(it) }.firstOrNull { it.type == "Grid" }
        if (grid != null) {
            menu.addSeparator()
            val ox = x - grid.x
            val oy = y - grid.y
            item("Split Row Here") { actions.gridSplit(grid.id, "row", oy) }
            item("Split Column Here") { actions.gridSplit(grid.id, "column", ox) }
            item("Delete Row (index…)") { askIndex("row")?.let { actions.gridDelete(grid.id, "row", it) } }
            item("Delete Column (index…)") { askIndex("column")?.let { actions.gridDelete(grid.id, "column", it) } }
        }
        menu.addSeparator()
        item("Add Default Event Handler") { actions.defaultEvent(hit) }
        menu.show(this, e.x, e.y)
    }

    private fun askIndex(kind: String): Int? =
        com.intellij.openapi.ui.Messages.showInputDialog(this, "Delete which $kind (0 = first)?", "Delete Grid ${kind.replaceFirstChar(Char::uppercase)}", null, "0", null)?.toIntOrNull()

    // ------------------------------------------------------------ painting

    override fun paintComponent(g: Graphics) {
        super.paintComponent(g)
        val img = image ?: return
        val g2 = g as Graphics2D
        val s = actions.scale()
        val (x0, y0) = origin()
        val w = (img.width * s).toInt()
        val h = (img.height * s).toInt()
        g2.setRenderingHint(RenderingHints.KEY_INTERPOLATION, RenderingHints.VALUE_INTERPOLATION_BILINEAR)
        g2.color = JBColor.WHITE
        g2.fillRect(x0, y0, w, h)
        g2.drawImage(img, x0, y0, w, h, null)
        g2.color = if (stale) JBColor.RED else JBColor.border()
        g2.drawRect(x0 - 1, y0 - 1, w + 1, h + 1)

        g2.stroke = BasicStroke(2f)
        for (n in selection) {
            g2.color = SELECTION
            g2.draw(toScreen(n))
            val d = drag
            if (d is Drag.Move) {
                g2.color = GHOST
                g2.draw(toScreen(n, d.dx, d.dy))
            } else if (d is Drag.Resize) {
                g2.color = GHOST
                g2.draw(toScreen(n, grow = Snap.handleDeltas(d.handle, d.dx, d.dy)))
            }
        }
        selection.singleOrNull()?.let { n ->
            g2.stroke = BasicStroke(1f)
            for ((name, r) in handles(n)) {
                if (n.id == "0" && name !in setOf("e", "s", "se")) continue
                g2.color = JBColor.WHITE; g2.fill(r)
                g2.color = SELECTION; g2.draw(r)
            }
        }
        g2.color = GUIDE
        g2.stroke = BasicStroke(1f, BasicStroke.CAP_BUTT, BasicStroke.JOIN_MITER, 1f, floatArrayOf(4f, 3f), 0f)
        for (guide in guides) {
            if (guide.vertical) { val gx = x0 + (guide.at * s).toInt(); g2.drawLine(gx, y0, gx, y0 + h) }
            else { val gy = y0 + (guide.at * s).toInt(); g2.drawLine(x0, gy, x0 + w, gy) }
        }
    }

    override fun getPreferredSize(): Dimension {
        val img = image ?: return Dimension(0, 0)
        val s = actions.scale()
        return Dimension((img.width * s).toInt() + 2 * MARGIN, (img.height * s).toInt() + 2 * MARGIN)
    }

    companion object {
        const val MARGIN = 16
        const val TOOLBOX_PREFIX = "wpfmac-toolbox:"
        private const val HANDLE = 7
        private val NUDGE = setOf(KeyEvent.VK_LEFT, KeyEvent.VK_RIGHT, KeyEvent.VK_UP, KeyEvent.VK_DOWN)
        private val SELECTION = JBColor(Color(0x2F, 0x7B, 0xF6), Color(0x55, 0x9C, 0xFF))
        private val GHOST = JBColor(Color(0x2F, 0x7B, 0xF6, 0x80), Color(0x55, 0x9C, 0xFF, 0x80))
        private val GUIDE = JBColor(Color(0xE0, 0x40, 0xA0), Color(0xF0, 0x60, 0xB0))
    }
}
