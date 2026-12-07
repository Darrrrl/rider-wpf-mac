package dev.riderwpfmac.designer

import com.intellij.icons.AllIcons
import com.intellij.openapi.actionSystem.ActionManager
import com.intellij.openapi.actionSystem.ActionUpdateThread
import com.intellij.openapi.actionSystem.AnAction
import com.intellij.openapi.actionSystem.AnActionEvent
import com.intellij.openapi.actionSystem.DefaultActionGroup
import com.intellij.openapi.actionSystem.ToggleAction
import com.intellij.openapi.editor.EditorFactory
import com.intellij.openapi.editor.event.DocumentEvent
import com.intellij.openapi.editor.event.DocumentListener
import com.intellij.openapi.fileEditor.FileDocumentManager
import com.intellij.openapi.fileEditor.FileEditorManager
import com.intellij.openapi.fileEditor.FileEditorManagerEvent
import com.intellij.openapi.fileEditor.FileEditorManagerListener
import com.intellij.openapi.fileEditor.OpenFileDescriptor
import com.intellij.openapi.project.DumbAware
import com.intellij.openapi.project.Project
import com.intellij.openapi.ui.ComboBox
import com.intellij.openapi.ui.SimpleToolWindowPanel
import com.intellij.openapi.util.Disposer
import com.intellij.openapi.vfs.VirtualFile
import com.intellij.openapi.wm.ToolWindow
import com.intellij.openapi.wm.ToolWindowFactory
import com.intellij.ui.ColoredListCellRenderer
import com.intellij.ui.JBColor
import com.intellij.ui.JBSplitter
import com.intellij.ui.components.JBLabel
import com.intellij.ui.components.JBList
import com.intellij.ui.components.JBScrollPane
import com.intellij.ui.content.ContentFactory
import com.intellij.util.ui.JBUI
import java.awt.BorderLayout
import java.awt.Dimension
import java.awt.FlowLayout
import java.awt.Graphics
import java.awt.Graphics2D
import java.awt.RenderingHints
import java.awt.event.MouseAdapter
import java.awt.event.MouseEvent
import java.awt.image.BufferedImage
import javax.swing.DefaultListModel
import javax.swing.JList
import javax.swing.JPanel

class DesignerToolWindowFactory : ToolWindowFactory, DumbAware {
    override fun createToolWindowContent(project: Project, toolWindow: ToolWindow) {
        val panel = DesignerPanel(project)
        val content = ContentFactory.getInstance().createContent(panel, "", false)
        toolWindow.contentManager.addContent(content)
        val service = WpfDesignerService.getInstance(project)
        service.view = panel
        Disposer.register(content) { if (service.view === panel) service.view = null }

        project.messageBus.connect(content).subscribe(FileEditorManagerListener.FILE_EDITOR_MANAGER, object : FileEditorManagerListener {
            override fun selectionChanged(event: FileEditorManagerEvent) {
                event.newFile?.let(service::show)
            }
        })
        EditorFactory.getInstance().eventMulticaster.addCaretListener(object : com.intellij.openapi.editor.event.CaretListener {
            override fun caretPositionChanged(event: com.intellij.openapi.editor.event.CaretEvent) {
                val file = FileDocumentManager.getInstance().getFile(event.editor.document) ?: return
                if (file == service.currentFile) panel.caretMoved(event.newPosition.line + 1, event.newPosition.column + 1)
            }
        }, content)
        EditorFactory.getInstance().eventMulticaster.addDocumentListener(object : DocumentListener {
            override fun documentChanged(event: DocumentEvent) {
                val file = FileDocumentManager.getInstance().getFile(event.document) ?: return
                if (file == service.currentFile || file.name.equals("App.xaml", true)) service.currentFile?.let(service::show)
            }
        }, content)
        FileEditorManager.getInstance(project).selectedFiles.firstOrNull()?.let(service::show)
            ?: panel.showMessage("Open a .xaml file of a WPF project to see it here.")
    }
}

/** Preview image with zoom, design-size choice, status line and the list of XAML problems. */
class DesignerPanel(private val project: Project) : SimpleToolWindowPanel(true, true), WpfDesignerService.View {
    private val service = WpfDesignerService.getInstance(project)
    private var image: BufferedImage? = null
    private var stale = false
    private var zoom = 1.0
    private var fit = true
    private var file: VirtualFile? = null
    private var root: TreeNode? = null
    private var selected: TreeNode? = null

    private val canvas = object : JPanel() {
        override fun paintComponent(g: Graphics) {
            super.paintComponent(g)
            val img = image ?: return
            val scale = currentScale()
            val w = (img.width * scale).toInt()
            val h = (img.height * scale).toInt()
            val x = maxOf(MARGIN, (width - w) / 2)
            val y = MARGIN
            (g as Graphics2D).setRenderingHint(RenderingHints.KEY_INTERPOLATION, RenderingHints.VALUE_INTERPOLATION_BILINEAR)
            g.color = JBColor.WHITE
            g.fillRect(x, y, w, h)
            g.drawImage(img, x, y, w, h, null)
            g.color = if (stale) JBColor.RED else JBColor.border()
            g.drawRect(x - 1, y - 1, w + 1, h + 1)
            selected?.let { n ->
                g.color = SELECTION
                g.stroke = java.awt.BasicStroke(2f)
                g.drawRect(x + (n.x * scale).toInt(), y + (n.y * scale).toInt(), maxOf(1, (n.width * scale).toInt()), maxOf(1, (n.height * scale).toInt()))
            }
        }

        override fun getPreferredSize(): Dimension {
            val img = image ?: return Dimension(0, 0)
            val s = currentScale()
            return Dimension((img.width * s).toInt() + 2 * MARGIN, (img.height * s).toInt() + 2 * MARGIN)
        }
    }
    private val scroll = JBScrollPane(canvas)
    private val properties = PropertiesTable { node, name, value -> service.setProperty(node, name, value) }
    private val status = JBLabel(" ").apply { border = JBUI.Borders.empty(2, 6) }
    private val problems = DefaultListModel<HostDiagnostic>()
    private val problemList = JBList(problems).apply {
        cellRenderer = object : ColoredListCellRenderer<HostDiagnostic>() {
            override fun customizeCellRenderer(list: JList<out HostDiagnostic>, value: HostDiagnostic, index: Int, selected: Boolean, hasFocus: Boolean) {
                icon = when (value.severity) { "Error" -> AllIcons.General.Error; "Warning" -> AllIcons.General.Warning; else -> AllIcons.General.Information }
                if (value.line > 0) append("${value.line}:${value.column}  ", com.intellij.ui.SimpleTextAttributes.GRAYED_ATTRIBUTES)
                append(value.message)
            }
        }
        addMouseListener(object : MouseAdapter() {
            override fun mouseClicked(e: MouseEvent) {
                val d = selectedValue ?: return
                val f = file ?: return
                if (d.line > 0) OpenFileDescriptor(project, f, d.line - 1, maxOf(0, d.column - 1)).navigate(true)
            }
        })
    }

    init {
        val sizes = ComboBox(Zoom.designSizes.map(Zoom::label).toTypedArray()).apply {
            addActionListener {
                service.designSize = Zoom.designSizes[selectedIndex]
                service.currentFile?.let(service::show)
            }
        }
        val actions = DefaultActionGroup(
            action("Zoom In", AllIcons.General.ZoomIn) { fit = false; zoom = Zoom.zoomIn(currentScale()); relayout() },
            action("Zoom Out", AllIcons.General.ZoomOut) { fit = false; zoom = Zoom.zoomOut(currentScale()); relayout() },
            action("Actual Size", AllIcons.General.ActualZoom) { fit = false; zoom = 1.0; relayout() },
            object : ToggleAction("Fit to Window", null, AllIcons.General.FitContent), DumbAware {
                override fun isSelected(e: AnActionEvent) = fit
                override fun setSelected(e: AnActionEvent, state: Boolean) { fit = state; relayout() }
                override fun getActionUpdateThread() = ActionUpdateThread.EDT
            },
            action("Refresh", AllIcons.Actions.Refresh) { service.currentFile?.let(service::show) },
            action("Restart Designer Host", AllIcons.Actions.Restart) { service.restart() },
        )
        val toolbar = ActionManager.getInstance().createActionToolbar("WpfDesigner", actions, true).apply { targetComponent = this@DesignerPanel }
        setToolbar(JPanel(FlowLayout(FlowLayout.LEFT, 0, 0)).apply { add(toolbar.component); add(sizes) })

        val top = JPanel(BorderLayout()).apply { add(scroll, BorderLayout.CENTER); add(status, BorderLayout.SOUTH) }
        val tabs = com.intellij.ui.components.JBTabbedPane().apply {
            addTab("Properties", JBScrollPane(properties))
            addTab("Problems", JBScrollPane(problemList))
        }
        setContent(JBSplitter(true, 0.6f).apply { firstComponent = top; secondComponent = tabs })
        canvas.addMouseListener(object : MouseAdapter() {
            override fun mousePressed(e: MouseEvent) {
                val img = image ?: return
                val tree = root ?: return
                val scale = currentScale()
                val x0 = maxOf(MARGIN, (canvas.width - (img.width * scale).toInt()) / 2)
                val node = DesignTree.hitTest(tree, (e.x - x0) / scale, (e.y - MARGIN) / scale) ?: return
                select(node)
                // jump to the element's '<' without taking focus from the designer
                file?.let { OpenFileDescriptor(project, it, node.line - 1, maxOf(0, node.column - 2)).navigate(false) }
            }
        })
        scroll.addComponentListener(object : java.awt.event.ComponentAdapter() {
            override fun componentResized(e: java.awt.event.ComponentEvent) { if (fit) relayout() }
        })
    }

    private fun action(text: String, icon: javax.swing.Icon, run: () -> Unit) = object : AnAction(text, null, icon), DumbAware {
        override fun actionPerformed(e: AnActionEvent) = run()
    }

    private fun currentScale(): Double {
        val img = image ?: return zoom
        return if (fit) Zoom.fit(img.width, img.height, scroll.viewport.width, scroll.viewport.height, MARGIN) else zoom
    }

    private fun relayout() {
        canvas.revalidate()
        canvas.repaint()
    }

    /** Selects the element around the caret (caret → preview). */
    fun caretMoved(line: Int, column: Int) {
        val node = root?.let { DesignTree.atCaret(it, line, column) } ?: return
        if (node.id != selected?.id) select(node)
    }

    private fun select(node: TreeNode) {
        selected = node
        service.loadProperties(node)
        canvas.repaint()
    }

    override fun showProperties(node: TreeNode, properties: List<WpfDesignerService.PropertyRow>) {
        if (node.id == selected?.id) this.properties.show(node, properties)
    }

    override fun showResult(file: VirtualFile, result: PreviewResult) {
        if (file != this.file) selected = null
        this.file = file
        if (result.image != null) image = result.image
        if (!result.stale) result.root?.let { tree ->
            root = tree
            // keep the selection across re-renders (ids are child-index paths, stable for attribute edits)
            selected = selected?.let { DesignTree.find(tree, it.id) }
            selected?.let(service::loadProperties) ?: this.properties.clear()
        }
        stale = result.stale
        problems.clear()
        result.diagnostics.forEach(problems::addElement)
        status.text = when {
            result.hostError != null -> "Designer host stopped: ${result.hostError} — use Restart."
            result.stale -> "${file.name}: showing the last good preview (see problems below)"
            else -> "${file.name} · ${image?.width}×${image?.height} · render ${result.renderMs.toInt()} ms · update ${result.latencyMs} ms"
        }
        relayout()
    }

    override fun showMessage(message: String) {
        javax.swing.SwingUtilities.invokeLater { status.text = message.lines().first(); if (message.lines().size > 1) status.toolTipText = message }
    }

    companion object {
        private const val MARGIN = 16
        private val SELECTION = JBColor(java.awt.Color(0x2F, 0x7B, 0xF6), java.awt.Color(0x55, 0x9C, 0xFF))
    }
}
