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

/** Design surface with zoom and design size, plus Properties, Toolbox, Outline and Problems tabs. */
class DesignerPanel(private val project: Project) : SimpleToolWindowPanel(true, true), WpfDesignerService.View, DesignSurface.Actions {
    private val service = WpfDesignerService.getInstance(project)
    private var zoom = 1.0
    private var fit = true
    private var file: VirtualFile? = null
    private var pendingSelect: Pair<Int, Int>? = null
    private var syncingOutline = false

    private val surface = DesignSurface(this)
    private val scroll = JBScrollPane(surface)
    private val status = JBLabel(" ").apply { border = JBUI.Borders.empty(2, 6) }
    private val properties = PropertiesTable { node, name, value -> service.setProperty(node, name, value) }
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
    private val toolboxModel = DefaultListModel<WpfDesignerService.ToolboxEntry>()
    private val toolbox = JBList(toolboxModel).apply {
        dragEnabled = true
        transferHandler = object : javax.swing.TransferHandler() {
            override fun getSourceActions(c: javax.swing.JComponent) = COPY
            override fun createTransferable(c: javax.swing.JComponent) =
                selectedValue?.let { java.awt.datatransfer.StringSelection(DesignSurface.TOOLBOX_PREFIX + it.name) }
        }
        cellRenderer = object : ColoredListCellRenderer<WpfDesignerService.ToolboxEntry>() {
            override fun customizeCellRenderer(list: JList<out WpfDesignerService.ToolboxEntry>, value: WpfDesignerService.ToolboxEntry, index: Int, selected: Boolean, hasFocus: Boolean) {
                append(value.name)
                if (index == 0 || toolboxModel[index - 1].category != value.category) append("  ${value.category}", com.intellij.ui.SimpleTextAttributes.GRAYED_SMALL_ATTRIBUTES)
            }
        }
        toolTipText = "Drag a control onto the design surface"
    }
    private val outlineRoot = javax.swing.tree.DefaultMutableTreeNode()
    private val outline = com.intellij.ui.treeStructure.Tree(javax.swing.tree.DefaultTreeModel(outlineRoot)).apply {
        isRootVisible = true
        cellRenderer = object : com.intellij.ui.ColoredTreeCellRenderer() {
            override fun customizeCellRenderer(tree: javax.swing.JTree, value: Any?, selected: Boolean, expanded: Boolean, leaf: Boolean, row: Int, hasFocus: Boolean) {
                val n = (value as? javax.swing.tree.DefaultMutableTreeNode)?.userObject as? TreeNode ?: return
                append(n.type)
                n.name?.let { append("  $it", com.intellij.ui.SimpleTextAttributes.GRAYED_ATTRIBUTES) }
            }
        }
        addTreeSelectionListener {
            if (syncingOutline) return@addTreeSelectionListener
            val nodes = selectionPaths.orEmpty().mapNotNull { ((it.lastPathComponent as javax.swing.tree.DefaultMutableTreeNode).userObject as? TreeNode) }
            if (nodes.isNotEmpty()) surface.select(nodes, navigate = true)
        }
    }

    init {
        val sizes = ComboBox(Zoom.designSizes.map(Zoom::label).toTypedArray()).apply {
            addActionListener {
                service.designSize = Zoom.designSizes[selectedIndex]
                service.currentFile?.let(service::show)
            }
        }
        val actions = DefaultActionGroup(
            action("Zoom In", AllIcons.General.ZoomIn) { fit = false; zoom = Zoom.zoomIn(scale()); relayout() },
            action("Zoom Out", AllIcons.General.ZoomOut) { fit = false; zoom = Zoom.zoomOut(scale()); relayout() },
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
            addTab("Toolbox", JBScrollPane(toolbox))
            addTab("Outline", JBScrollPane(outline))
            addTab("Problems", JBScrollPane(problemList))
        }
        setContent(JBSplitter(true, 0.6f).apply { firstComponent = top; secondComponent = tabs })
        scroll.addComponentListener(object : java.awt.event.ComponentAdapter() {
            override fun componentResized(e: java.awt.event.ComponentEvent) { if (fit) relayout() }
        })
    }

    private fun action(text: String, icon: javax.swing.Icon, run: () -> Unit) = object : AnAction(text, null, icon), DumbAware {
        override fun actionPerformed(e: AnActionEvent) = run()
    }

    override fun scale(): Double {
        val img = surface.image ?: return zoom
        return if (fit) Zoom.fit(img.width, img.height, scroll.viewport.width, scroll.viewport.height, DesignSurface.MARGIN) else zoom
    }

    private fun relayout() {
        surface.revalidate()
        surface.repaint()
    }

    // ------------------------------------------------------------ DesignSurface.Actions

    override fun selectionChanged(nodes: List<TreeNode>, navigate: Boolean) {
        nodes.lastOrNull()?.let(service::loadProperties) ?: properties.clear()
        syncOutline(nodes)
        val n = nodes.lastOrNull() ?: return
        // jump to the element's '<' without taking focus from the designer
        if (navigate) file?.let { OpenFileDescriptor(project, it, n.line - 1, maxOf(0, n.column - 2)).navigate(false) }
    }

    override fun move(ids: List<String>, dx: Double, dy: Double) = run(Gestures.move(ids, dx, dy))
    override fun resize(id: String, left: Double, top: Double, right: Double, bottom: Double) = run(Gestures.resize(id, left, top, right, bottom))
    override fun delete(ids: List<String>) = run(Gestures.delete(ids))
    override fun copy(ids: List<String>) = service.copy(ids)
    override fun paste(targetId: String) = service.paste(targetId)
    override fun drop(toolboxItem: String, x: Double, y: Double) = run(Gestures.add(toolboxItem, x, y))
    override fun gridSplit(gridId: String, kind: String, offset: Double) = run(Gestures.gridSplit(gridId, kind, offset))
    override fun gridDelete(gridId: String, kind: String, index: Int) = run(Gestures.gridDelete(gridId, kind, index))
    override fun defaultEvent(node: TreeNode) = service.defaultEvent(node)

    private fun run(r: Gestures.Request) = service.gesture(r.method, r.params, r.label)

    // ------------------------------------------------------------ view

    /** Selects the element around the caret (caret → preview). */
    fun caretMoved(line: Int, column: Int) {
        val node = surface.root?.let { DesignTree.atCaret(it, line, column) } ?: return
        if (surface.selection.singleOrNull()?.id != node.id) surface.select(listOf(node))
    }

    override fun selectAfterRender(line: Int, column: Int) {
        pendingSelect = line to column
    }

    override fun showProperties(node: TreeNode, properties: List<WpfDesignerService.PropertyRow>) {
        if (node.id == surface.selection.lastOrNull()?.id) this.properties.show(node, properties)
    }

    override fun showToolbox(items: List<WpfDesignerService.ToolboxEntry>) {
        toolboxModel.clear()
        items.forEach(toolboxModel::addElement)
    }

    override fun showResult(file: VirtualFile, result: PreviewResult) {
        val switched = file != this.file
        this.file = file
        if (result.image != null) surface.image = result.image
        surface.stale = result.stale
        if (!result.stale) result.root?.let { tree ->
            if (switched) surface.select(emptyList())
            surface.refresh(tree)
            pendingSelect?.let { (l, c) -> findAt(tree, l, c)?.let { surface.select(listOf(it)) } }
            pendingSelect = null
            rebuildOutline(tree)
            surface.selection.lastOrNull()?.let(service::loadProperties) ?: properties.clear()
            if (switched || toolboxModel.isEmpty) service.loadToolbox()
        }
        problems.clear()
        result.diagnostics.forEach(problems::addElement)
        status.text = when {
            result.hostError != null -> "Designer host stopped: ${result.hostError} — use Restart."
            result.stale -> "${file.name}: showing the last good preview (see Problems)"
            else -> "${file.name} · ${surface.image?.width}×${surface.image?.height} · render ${result.renderMs.toInt()} ms · update ${result.latencyMs} ms"
        }
        relayout()
    }

    private fun findAt(n: TreeNode, line: Int, column: Int): TreeNode? =
        if (n.line == line && n.column == column) n else n.children.firstNotNullOfOrNull { findAt(it, line, column) }

    private fun rebuildOutline(tree: TreeNode) {
        fun build(n: TreeNode): javax.swing.tree.DefaultMutableTreeNode =
            javax.swing.tree.DefaultMutableTreeNode(n).also { t -> n.children.forEach { t.add(build(it)) } }
        syncingOutline = true
        try {
            outlineRoot.removeAllChildren()
            outlineRoot.userObject = tree
            tree.children.forEach { outlineRoot.add(build(it)) }
            (outline.model as javax.swing.tree.DefaultTreeModel).reload()
            com.intellij.util.ui.tree.TreeUtil.expandAll(outline)
        } finally {
            syncingOutline = false
        }
        syncOutline(surface.selection)
    }

    private fun syncOutline(nodes: List<TreeNode>) {
        syncingOutline = true
        try {
            val ids = nodes.map { it.id }.toSet()
            val paths = com.intellij.util.ui.tree.TreeUtil.treeNodeTraverser(outlineRoot).filter(javax.swing.tree.DefaultMutableTreeNode::class.java)
                .filter { (it.userObject as? TreeNode)?.id in ids }.map { javax.swing.tree.TreePath(it.path) }.toList()
            outline.selectionPaths = paths.toTypedArray()
        } finally {
            syncingOutline = false
        }
    }

    override fun showMessage(message: String) {
        javax.swing.SwingUtilities.invokeLater { status.text = message.lines().first(); if (message.lines().size > 1) status.toolTipText = message }
    }
}
