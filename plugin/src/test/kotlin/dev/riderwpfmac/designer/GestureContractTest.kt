package dev.riderwpfmac.designer

import com.google.gson.JsonObject
import org.junit.After
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test
import java.nio.file.Files
import java.nio.file.Path
import kotlin.io.path.readText

/**
 * Every request the tool window sends (built by [Gestures]) is understood by the real host. The exact XAML of each
 * gesture is pinned by the .NET DesignerSessionTests; here the plugin side of the contract is checked end to end.
 */
class GestureContractTest {
    private val root = Path.of(System.getProperty("repo.root"))
    private val host = DesignerHost(listOf(root.resolve("host/Host/bin/Debug/net10.0-windows/Host").toString()))
    private var version = 0L
    private var text = """
        <Window x:Class="Hello.MainWindow"
                xmlns="http://schemas.microsoft.com/winfx/2006/xaml/presentation"
                xmlns:x="http://schemas.microsoft.com/winfx/2006/xaml"
                Title="Designer" Width="400" Height="300">
            <Grid>
            </Grid>
        </Window>
    """.trimIndent()
    private lateinit var tree: TreeNode

    @After
    fun close() = host.close()

    private fun render() {
        val dll = root.resolve("samples/Hello/bin/librewpf/Debug/net10.0-windows/Hello.dll")
        assertTrue("build the samples first (./check.sh)", Files.exists(dll))
        val state = host.open(PreviewController.snapshot(PreviewInput("MainWindow.xaml", text, null, dll.toString()), ++version))
        tree = DesignTree.parse(state.getAsJsonObject("tree"))
    }

    private fun run(r: Gestures.Request): JsonObject {
        val result = host.invoke(r.method, r.params.deepCopy().apply { addProperty("text", text) }).asJsonObject
        text = TextEdits.apply(text, TextEdits.parse(result.getAsJsonArray("edits")))
        render()
        return result
    }

    private fun all(n: TreeNode): List<TreeNode> = listOf(n) + n.children.flatMap(::all)
    private fun id(type: String, i: Int = 0) = all(tree).filter { it.type == type }[i].id

    @Test
    fun everyGestureRoundTrips() {
        render()
        val added = run(Gestures.add("Button", 40.0, 30.0))
        assertEquals(6, added.get("selectLine").asInt)
        assertTrue(text, text.contains("<Button Content=\"Button\" HorizontalAlignment=\"Left\" Margin=\"40,30,0,0\" VerticalAlignment=\"Top\"/>"))
        run(Gestures.move(listOf(id("Button")), 10.0, 5.0))
        assertTrue(text, text.contains("Margin=\"50,35,0,0\""))
        run(Gestures.resize(id("Button"), 0.0, 0.0, 20.0, 0.0))
        assertTrue(text, text.contains(" Width=\""))
        run(Gestures.gridSplit(id("Grid"), "column", 200.0))
        run(Gestures.gridSplit(id("Grid"), "row", 150.0))
        assertTrue(text, text.contains("<ColumnDefinition Width=\"200*\"/>") && text.contains("<RowDefinition Height=\"150*\"/>"))
        run(Gestures.gridDelete(id("Grid"), "column", 1))
        assertEquals(text, 1, Regex("<ColumnDefinition ").findAll(text).count())
        val copied = host.invoke("design/copy", Gestures.copy(listOf(id("Button"))).apply { addProperty("text", text) }).asString
        run(Gestures.paste(id("Grid"), copied))
        assertEquals(2, all(tree).count { it.type == "Button" })
        run(Gestures.delete(listOf(id("Button", 1))))
        assertEquals(1, all(tree).count { it.type == "Button" })
        val event = host.invoke("design/default-event", Gestures.defaultEvent(id("Button"), root.resolve("samples/Hello/MainWindow.xaml.cs").readText())
            .apply { addProperty("text", text) }).asJsonObject
        assertEquals("Button_Click", event.get("handler").asString)
    }
}
