package dev.riderwpfmac.designer

import com.intellij.openapi.Disposable
import com.intellij.openapi.application.ApplicationManager
import com.intellij.openapi.application.PathManager
import com.intellij.openapi.command.WriteCommandAction
import com.google.gson.JsonObject
import com.intellij.openapi.components.Service
import com.intellij.openapi.components.service
import com.intellij.openapi.fileEditor.FileDocumentManager
import com.intellij.openapi.progress.ProgressIndicator
import com.intellij.openapi.progress.Task
import com.intellij.openapi.project.Project
import com.intellij.openapi.vfs.LocalFileSystem
import com.intellij.openapi.vfs.VirtualFile
import dev.riderwpfmac.WpfMac
import dev.riderwpfmac.WpfMacTools
import java.nio.file.Files
import java.nio.file.Path
import java.util.concurrent.ConcurrentHashMap
import kotlin.io.path.extension
import kotlin.io.path.isRegularFile
import kotlin.io.path.readText

/** One designer host and preview pipeline per WPF project; follows the XAML file shown in the editor. */
@Service(Service.Level.PROJECT)
class WpfDesignerService(private val project: Project) : Disposable {
    interface View {
        fun showResult(file: VirtualFile, result: PreviewResult)
        fun showMessage(message: String)
        fun showProperties(node: TreeNode, properties: List<PropertyRow>)
        fun showToolbox(items: List<ToolboxEntry>)
        /** Select the element at this source position after the next render (e.g. a dropped element). */
        fun selectAfterRender(line: Int, column: Int)
    }

    data class ToolboxEntry(val name: String, val category: String)

    data class PropertyRow(val name: String, val category: String, val xamlValue: String?, val value: String?, val kind: String, val choices: List<String>?)

    private class Session(val host: DesignerHost, val controller: PreviewController)

    private val sessions = ConcurrentHashMap<Path, Session>()
    private val buildsStarted = ConcurrentHashMap.newKeySet<Path>()

    @Volatile var view: View? = null
    /** The result currently on screen; edits are only applied to the text it was rendered from. */
    @Volatile var shown: PreviewResult? = null
        private set
    @Volatile var currentFile: VirtualFile? = null
        private set
    var designSize: Pair<Int, Int>? = null

    private var listening = false

    /**
     * Makes [panel] the view that receives results (the tool window or a "WPF Designer" editor tab; the last one shown
     * wins) and starts following editor selection, edits and the caret, once per project.
     */
    fun attach(panel: DesignerPanel, disposable: com.intellij.openapi.Disposable) {
        view = panel
        com.intellij.openapi.util.Disposer.register(disposable) { if (view === panel) view = null }
        if (listening) return
        listening = true
        project.messageBus.connect(this).subscribe(com.intellij.openapi.fileEditor.FileEditorManagerListener.FILE_EDITOR_MANAGER,
            object : com.intellij.openapi.fileEditor.FileEditorManagerListener {
                override fun selectionChanged(event: com.intellij.openapi.fileEditor.FileEditorManagerEvent) {
                    event.newFile?.let(::show)
                }
            })
        val multicaster = com.intellij.openapi.editor.EditorFactory.getInstance().eventMulticaster
        multicaster.addDocumentListener(object : com.intellij.openapi.editor.event.DocumentListener {
            override fun documentChanged(event: com.intellij.openapi.editor.event.DocumentEvent) {
                val file = FileDocumentManager.getInstance().getFile(event.document) ?: return
                if (file == currentFile || file.name.equals("App.xaml", true)) currentFile?.let(::show)
            }
        }, this)
        multicaster.addCaretListener(object : com.intellij.openapi.editor.event.CaretListener {
            override fun caretPositionChanged(event: com.intellij.openapi.editor.event.CaretEvent) {
                val file = FileDocumentManager.getInstance().getFile(event.editor.document) ?: return
                if (file == currentFile) (view as? DesignerPanel)?.caretMoved(event.newPosition.line + 1, event.newPosition.column + 1)
            }
        }, this)
    }

    /** Called on the EDT when a file is selected or edited. */
    fun show(file: VirtualFile) {
        if (file.extension?.lowercase() != "xaml" || !file.isInLocalFileSystem) return
        currentFile = file
        val input = input(file) ?: return
        val csproj = WpfMac.findWpfProjectFor(file.toNioPath())!!
        session(csproj).controller.submit(input)
    }

    fun restart() {
        val file = currentFile ?: return
        val input = input(file) ?: return
        session(WpfMac.findWpfProjectFor(file.toNioPath())!!).controller.restart(input)
    }

    private fun input(file: VirtualFile): PreviewInput? {
        val csproj = WpfMac.findWpfProjectFor(file.toNioPath())
        if (csproj == null) {
            view?.showMessage("${file.name} is not part of a WPF project (no .csproj with UseWPF above it).")
            return null
        }
        val text = FileDocumentManager.getInstance().getDocument(file)?.text ?: return null
        val dll = WpfMac.expectedDll(csproj)
        if (!Files.exists(dll)) buildOnce(csproj, file)
        return PreviewInput(
            primaryFileName = csproj.parent.relativize(file.toNioPath()).toString(),
            text = text,
            stamp = FileDocumentManager.getInstance().getDocument(file)!!.modificationStamp,
            appXaml = appXaml(csproj),
            assemblyPath = dll.takeIf { Files.exists(it) }?.toString(),
            designWidth = designSize?.first,
            designHeight = designSize?.second,
        )
    }

    /** The project's own controls need its assembly; build it once in the background, then refresh. */
    private fun buildOnce(csproj: Path, file: VirtualFile) {
        if (!buildsStarted.add(csproj)) return
        object : Task.Backgroundable(project, "Building ${csproj.fileName} with LibreWPF for the designer") {
            override fun run(indicator: ProgressIndicator) {
                val result = WpfMacTools.build(project, csproj)
                if (!result.succeeded) view?.showMessage("Building the project failed, so its own controls are not shown:\n" + result.errors.take(5).joinToString("\n"))
            }

            override fun onSuccess() {
                if (currentFile == file) show(file)
            }
        }.queue()
    }

    private fun appXaml(csproj: Path): String? {
        val dir = csproj.parent
        val candidates = Files.list(dir).use { s -> s.filter { it.isRegularFile() && it.extension.equals("xaml", true) }.toList() }
        val app = candidates.firstOrNull { it.fileName.toString().equals("App.xaml", true) }
            ?: candidates.firstOrNull { runCatching { it.readText().trimStart().let { t -> Regex("^(<\\?xml[^>]*>\\s*)?<Application[\\s>]").containsMatchIn(t) } }.getOrDefault(false) }
            ?: return null
        val vf = LocalFileSystem.getInstance().findFileByNioFile(app)
        return vf?.let { FileDocumentManager.getInstance().getDocument(it)?.text } ?: app.readText()
    }

    private fun session(csproj: Path): Session = sessions.computeIfAbsent(csproj) {
        val hostDll = WpfMacTools.hostDll()
        val command = if (hostDll != null) listOf(WpfMacTools.dotnet(project), hostDll.toString()) else listOf("false")
        val log = PathManager.getLogDir().resolve("wpf-designer-host.log").toFile()
        val host = DesignerHost(command, { state, message ->
            if (message != null && state == DesignerHost.State.Disabled) view?.showMessage(message)
        }, stderrLog = log)
        Session(host, PreviewController(host) { result ->
            val file = currentFile ?: return@PreviewController
            ApplicationManager.getApplication().invokeLater({
                shown = result
                view?.showResult(file, result)
            }, project.disposed)
        })
    }

    private fun currentSession(): Session? = currentFile?.let { WpfMac.findWpfProjectFor(it.toNioPath()) }?.let { sessions[it] }

    /** Loads the Properties panel for [node] in the background. */
    fun loadProperties(node: TreeNode) {
        val session = currentSession() ?: return
        ApplicationManager.getApplication().executeOnPooledThread {
            val rows = runCatching {
                session.host.invoke("design/properties", JsonObject().apply { addProperty("id", node.id) }).asJsonArray.map {
                    val o = it.asJsonObject
                    fun str(k: String) = o.get(k)?.takeIf { e -> !e.isJsonNull }?.asString
                    PropertyRow(str("name")!!, str("category")!!, str("xamlValue"), str("value"), str("kind")!!,
                        o.get("choices")?.takeIf { c -> c.isJsonArray }?.asJsonArray?.map { c -> c.asString })
                }
            }.getOrElse { emptyList() }
            ApplicationManager.getApplication().invokeLater({ view?.showProperties(node, rows) }, project.disposed)
        }
    }

    /**
     * Sets ([value]) or removes (null) a XAML attribute of [node]: xaml-edit in the host computes the minimal edit, which is
     * applied to the editor document as one undoable command.
     */
    fun setProperty(node: TreeNode, name: String, value: String?) {
        val file = currentFile ?: return
        val document = FileDocumentManager.getInstance().getDocument(file) ?: return
        val session = currentSession() ?: return
        if (shown?.input?.stamp != document.modificationStamp) {
            view?.showMessage("The preview is still updating; try the change again in a moment.")
            return
        }
        val text = document.text
        val stamp = document.modificationStamp
        ApplicationManager.getApplication().executeOnPooledThread {
            val params = JsonObject().apply {
                addProperty("text", text); addProperty("line", node.line); addProperty("column", node.column)
                addProperty("name", name); addProperty("value", value)
            }
            val edits = runCatching { TextEdits.parse(session.host.invoke("edit/set-attribute", params).asJsonObject.getAsJsonArray("edits")) }
                .getOrElse { e -> view?.showMessage("Could not change $name: ${e.message}"); return@executeOnPooledThread }
            ApplicationManager.getApplication().invokeLater({
                if (document.modificationStamp != stamp) return@invokeLater view?.showMessage("The document changed meanwhile; the edit was not applied.") ?: Unit
                WriteCommandAction.runWriteCommandAction(project, "Set $name", "WpfDesigner", {
                    edits.forEach { document.replaceString(it.offset, it.offset + it.length, it.text) }
                })
            }, project.disposed)
        }
    }

    fun loadToolbox() {
        val session = currentSession() ?: return
        ApplicationManager.getApplication().executeOnPooledThread {
            val items = runCatching {
                session.host.invoke("design/toolbox", JsonObject()).asJsonArray.map {
                    ToolboxEntry(it.asJsonObject.get("name").asString, it.asJsonObject.get("category").asString)
                }
            }.getOrElse { return@executeOnPooledThread }
            ApplicationManager.getApplication().invokeLater({ view?.showToolbox(items) }, project.disposed)
        }
    }

    /**
     * Runs a designer gesture ("design/move", "design/add-element", ...) on the text of the visible preview and applies the
     * returned edit to the editor as one undoable command named [label].
     */
    fun gesture(method: String, params: JsonObject, label: String) {
        val file = currentFile ?: return
        val document = FileDocumentManager.getInstance().getDocument(file) ?: return
        val session = currentSession() ?: return
        if (shown?.input?.stamp != document.modificationStamp) {
            view?.showMessage("The preview is still updating; try again in a moment.")
            return
        }
        val stamp = document.modificationStamp
        params.addProperty("text", document.text)
        ApplicationManager.getApplication().executeOnPooledThread {
            val result = runCatching { session.host.invoke(method, params).asJsonObject }
                .getOrElse { e -> view?.showMessage("$label: ${e.message}"); return@executeOnPooledThread }
            val edits = TextEdits.parse(result.getAsJsonArray("edits"))
            ApplicationManager.getApplication().invokeLater({
                if (document.modificationStamp != stamp) return@invokeLater view?.showMessage("The document changed meanwhile; $label was not applied.") ?: Unit
                if (edits.isEmpty()) return@invokeLater
                val line = result.get("selectLine")?.asInt ?: 0
                if (line > 0) view?.selectAfterRender(line, result.get("selectColumn").asInt)
                WriteCommandAction.runWriteCommandAction(project, label, "WpfDesigner", {
                    edits.forEach { document.replaceString(it.offset, it.offset + it.length, it.text) }
                })
            }, project.disposed)
        }
    }

    fun copy(ids: List<String>) {
        val document = currentFile?.let { FileDocumentManager.getInstance().getDocument(it) } ?: return
        val session = currentSession() ?: return
        val params = Gestures.copy(ids).apply { addProperty("text", document.text) }
        ApplicationManager.getApplication().executeOnPooledThread {
            val xaml = runCatching { session.host.invoke("design/copy", params).asString }.getOrElse { return@executeOnPooledThread }
            ApplicationManager.getApplication().invokeLater {
                com.intellij.openapi.ide.CopyPasteManager.getInstance().setContents(java.awt.datatransfer.StringSelection(xaml))
            }
        }
    }

    fun paste(targetId: String) {
        val xaml = com.intellij.openapi.ide.CopyPasteManager.getInstance().getContents<String>(java.awt.datatransfer.DataFlavor.stringFlavor)
            ?.takeIf { it.trimStart().startsWith("<") } ?: return
        Gestures.paste(targetId, xaml).let { gesture(it.method, it.params, it.label) }
    }

    /** Double-click: hook the default event in XAML and add the handler to the code-behind (one undoable command). */
    fun defaultEvent(node: TreeNode) {
        val file = currentFile ?: return
        val document = FileDocumentManager.getInstance().getDocument(file) ?: return
        val csFile = file.parent.findChild(file.name + ".cs")
            ?: return view?.showMessage("${file.name}.cs not found; the handler needs a code-behind file.") ?: Unit
        val csDocument = FileDocumentManager.getInstance().getDocument(csFile) ?: return
        val session = currentSession() ?: return
        if (shown?.input?.stamp != document.modificationStamp) return view?.showMessage("The preview is still updating; try again in a moment.") ?: Unit
        val stamps = document.modificationStamp to csDocument.modificationStamp
        val params = Gestures.defaultEvent(node.id, csDocument.text).apply { addProperty("text", document.text) }
        ApplicationManager.getApplication().executeOnPooledThread {
            val r = runCatching { session.host.invoke("design/default-event", params).asJsonObject }
                .getOrElse { e -> view?.showMessage("Event handler: ${e.message}"); return@executeOnPooledThread }
            ApplicationManager.getApplication().invokeLater({
                if ((document.modificationStamp to csDocument.modificationStamp) != stamps) return@invokeLater
                val xamlEdits = TextEdits.parse(r.getAsJsonArray("edits"))
                val csEdit = r.get("codeBehindEdit")?.takeIf { it.isJsonObject }?.asJsonObject
                WriteCommandAction.runWriteCommandAction(project, "Add ${r.get("handler").asString}", "WpfDesigner", {
                    xamlEdits.forEach { document.replaceString(it.offset, it.offset + it.length, it.text) }
                    csEdit?.let { csDocument.replaceString(it.get("offset").asInt, it.get("offset").asInt + it.get("length").asInt, it.get("text").asString) }
                })
                com.intellij.openapi.fileEditor.OpenFileDescriptor(project, csFile, r.get("caretOffset").asInt).navigate(true)
            }, project.disposed)
        }
    }

    override fun dispose() {
        sessions.values.forEach { it.controller.close(); it.host.close() }
        sessions.clear()
    }

    companion object {
        fun getInstance(project: Project): WpfDesignerService = project.service()
    }
}
