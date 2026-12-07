package dev.riderwpfmac.designer

import com.intellij.openapi.ui.ComboBox
import com.intellij.ui.SimpleTextAttributes
import com.intellij.ui.ColoredTableCellRenderer
import com.intellij.ui.table.JBTable
import javax.swing.DefaultCellEditor
import javax.swing.JTable
import javax.swing.table.AbstractTableModel
import javax.swing.table.TableCellEditor

/**
 * Category / Property / Value. Values set in XAML are shown as written (bindings stay text); others show the effective
 * value in gray. Editing writes the attribute; clearing a value removes it.
 */
class PropertiesTable(private val onEdit: (TreeNode, String, String?) -> Unit) : JBTable() {
    private var node: TreeNode? = null
    private var rows: List<WpfDesignerService.PropertyRow> = emptyList()

    private val tableModel = object : AbstractTableModel() {
        override fun getRowCount() = rows.size
        override fun getColumnCount() = 3
        override fun getColumnName(column: Int) = listOf("Category", "Property", "Value")[column]
        override fun isCellEditable(row: Int, column: Int) = column == 2
        override fun getValueAt(row: Int, column: Int): Any? = rows[row].let { listOf(it.category, it.name, it.xamlValue ?: "")[column] }
        override fun setValueAt(value: Any?, row: Int, column: Int) {
            val r = rows[row]
            val n = node ?: return
            val text = (value as? String)?.takeIf { it.isNotBlank() }
            if (text != r.xamlValue) onEdit(n, r.name, text)
        }
    }

    init {
        model = tableModel
        setShowGrid(false)
        columnModel.getColumn(0).preferredWidth = 70
        columnModel.getColumn(1).preferredWidth = 120
        columnModel.getColumn(2).preferredWidth = 200
        columnModel.getColumn(2).cellRenderer = object : ColoredTableCellRenderer() {
            override fun customizeCellRenderer(table: JTable, value: Any?, selected: Boolean, hasFocus: Boolean, row: Int, column: Int) {
                val r = rows.getOrNull(row) ?: return
                if (r.xamlValue != null) append(r.xamlValue, SimpleTextAttributes.REGULAR_BOLD_ATTRIBUTES)
                else append(r.value ?: "", SimpleTextAttributes.GRAYED_ITALIC_ATTRIBUTES)
            }
        }
        columnModel.getColumn(0).cellRenderer = object : ColoredTableCellRenderer() {
            override fun customizeCellRenderer(table: JTable, value: Any?, selected: Boolean, hasFocus: Boolean, row: Int, column: Int) {
                // show the category only on its first row
                if (row == 0 || rows[row - 1].category != rows[row].category) append(value as String, SimpleTextAttributes.GRAYED_SMALL_ATTRIBUTES)
            }
        }
    }

    override fun getCellEditor(row: Int, column: Int): TableCellEditor {
        val choices = rows.getOrNull(row)?.choices ?: return super.getCellEditor(row, column)
        return DefaultCellEditor(ComboBox((listOf("") + choices).toTypedArray()).apply { isEditable = true })
    }

    fun show(node: TreeNode, rows: List<WpfDesignerService.PropertyRow>) {
        if (isEditing) cellEditor.cancelCellEditing()
        this.node = node
        this.rows = rows
        tableModel.fireTableDataChanged()
    }

    fun clear() {
        node?.let { show(it, emptyList()) }
    }
}
