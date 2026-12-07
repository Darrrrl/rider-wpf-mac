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
    }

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

    override fun dispose() {
        sessions.values.forEach { it.controller.close(); it.host.close() }
        sessions.clear()
    }

    companion object {
        fun getInstance(project: Project): WpfDesignerService = project.service()
    }
}
