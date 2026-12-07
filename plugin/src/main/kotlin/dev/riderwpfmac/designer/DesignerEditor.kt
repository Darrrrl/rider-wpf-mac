package dev.riderwpfmac.designer

import com.intellij.openapi.fileEditor.FileEditor
import com.intellij.openapi.fileEditor.FileEditorPolicy
import com.intellij.openapi.fileEditor.FileEditorProvider
import com.intellij.openapi.fileEditor.FileEditorState
import com.intellij.openapi.project.DumbAware
import com.intellij.openapi.project.Project
import com.intellij.openapi.util.UserDataHolderBase
import com.intellij.openapi.vfs.VirtualFile
import dev.riderwpfmac.WpfMac
import java.beans.PropertyChangeListener

/**
 * Adds a "WPF Designer" tab to the editor of every .xaml file in a WPF project, next to Rider's own text editor
 * (Rider's XAML preview only works on Windows).
 */
class DesignerEditorProvider : FileEditorProvider, DumbAware {
    override fun accept(project: Project, file: VirtualFile) =
        file.extension.equals("xaml", ignoreCase = true) && file.isInLocalFileSystem &&
            runCatching { WpfMac.findWpfProjectFor(file.toNioPath()) != null }.getOrDefault(false)

    override fun createEditor(project: Project, file: VirtualFile): FileEditor = DesignerEditor(project, file)
    override fun getEditorTypeId() = "wpf-mac-designer"
    override fun getPolicy() = FileEditorPolicy.PLACE_AFTER_DEFAULT_EDITOR
}

class DesignerEditor(private val project: Project, private val file: VirtualFile) : UserDataHolderBase(), FileEditor {
    private val panel = DesignerPanel(project)

    override fun getComponent() = panel
    override fun getPreferredFocusedComponent() = panel
    override fun getName() = "WPF Designer"
    override fun getFile() = file
    override fun setState(state: FileEditorState) {}
    override fun isModified() = false
    override fun isValid() = file.isValid

    /** The tab became visible: route results here and render this file. */
    override fun selectNotify() {
        val service = WpfDesignerService.getInstance(project)
        service.attach(panel, this)
        service.show(file)
    }

    override fun addPropertyChangeListener(listener: PropertyChangeListener) {}
    override fun removePropertyChangeListener(listener: PropertyChangeListener) {}
    override fun dispose() {} // attach() registered this editor as the panel's lifetime
}
