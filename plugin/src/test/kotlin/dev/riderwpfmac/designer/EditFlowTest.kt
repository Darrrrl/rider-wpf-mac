package dev.riderwpfmac.designer

import com.google.gson.JsonObject
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.nio.file.Files
import java.nio.file.Path
import kotlin.io.path.readText

/** Click → element → properties → attribute edit, as the tool window does it, against the real host. */
class EditFlowTest {
    private val root = Path.of(System.getProperty("repo.root"))
    private val host = DesignerHost(listOf(root.resolve("host/Host/bin/Debug/net10.0-windows/Host").toString()))
    private val dir = root.resolve("samples/Layouts")
    private val text = dir.resolve("MainWindow.xaml").readText()

    @After
    fun close() = host.close()

    private fun render(text: String, version: Long): TreeNode {
        val dll = dir.resolve("bin/librewpf/Debug/net10.0-windows/Layouts.dll")
        assertTrue("build the samples first (./check.sh)", Files.exists(dll))
        val input = PreviewInput("MainWindow.xaml", text, dir.resolve("App.xaml").readText(), dll.toString())
        return DesignTree.parse(host.open(PreviewController.snapshot(input, version)).getAsJsonObject("tree"))
    }

    private fun setAttribute(text: String, node: TreeNode, name: String, value: String?): String {
        val params = JsonObject().apply {
            addProperty("text", text); addProperty("line", node.line); addProperty("column", node.column)
            addProperty("name", name); addProperty("value", value)
        }
        return TextEdits.apply(text, TextEdits.parse(host.invoke("edit/set-attribute", params).asJsonObject.getAsJsonArray("edits")))
    }

    @Test
    fun clickSelectEditAndUndoRoundTrip() {
        val tree = render(text, 1)
        // the second button in the left StackPanel, by clicking into it
        val button = DesignTree.hitTest(tree, 20.0, 80.0)!!
        assertEquals("Button" to 11, button.type to button.line)

        val props = host.invoke("design/properties", JsonObject().apply { addProperty("id", button.id) }).asJsonArray
            .associate { it.asJsonObject.get("name").asString to it.asJsonObject }
        assertEquals("Two", props.getValue("Content").get("xamlValue").asString)

        val changed = setAttribute(text, button, "Content", "Zwei & mehr")
        val diff = text.lines().zip(changed.lines()).filter { (a, b) -> a != b }
        assertEquals(listOf("            <Button Content=\"Two\" Margin=\"6\" />" to "            <Button Content=\"Zwei &amp; mehr\" Margin=\"6\" />"), diff)

        val again = DesignTree.find(render(changed, 2), button.id)!!
        assertEquals(button.line, again.line)
        // "undo" by writing the old value back gives the original bytes
        assertEquals(text, setAttribute(changed, again, "Content", "Two"))
        // a new attribute and its removal also round-trip
        val withWidth = setAttribute(text, button, "Width", "80")
        assertEquals(text, setAttribute(withWidth, button, "Width", null))
    }
}
