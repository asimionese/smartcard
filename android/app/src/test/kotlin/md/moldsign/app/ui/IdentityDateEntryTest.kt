package md.moldsign.app.ui

import androidx.compose.ui.text.TextRange
import androidx.compose.ui.text.input.TextFieldValue
import md.moldsign.app.ui.screens.identityInput
import org.junit.Assert.assertEquals
import org.junit.Test

class IdentityDateEntryTest {
    @Test fun keypadDigitsStayInOrderAcrossBothSeparators() {
        var value = TextFieldValue()
        val expected = listOf("2", "29", "29 0", "29 02", "29 02 2", "29 02 20", "29 02 200", "29 02 2000")
        "29022000".forEachIndexed { index, digit ->
            val cursor = value.selection.end
            value = identityInput(TextFieldValue(value.text.substring(0, cursor) + digit + value.text.substring(cursor),
                TextRange(cursor + 1)), date = true)
            assertEquals(expected[index], value.text)
            assertEquals(value.text.length, value.selection.end)
        }
    }

    @Test fun editingDayOrYearPreservesTheRestAndTheCursor() {
        val changed = identityInput(TextFieldValue("31 02 2000", TextRange(2)), date = true)
        assertEquals("31 02 2000", changed.text)
        assertEquals(2, changed.selection.end)
        val pasted = identityInput(TextFieldValue("29/02/2000", TextRange(10, 6)), date = true)
        assertEquals("29 02 2000", pasted.text)
        assertEquals(TextRange(10, 6), pasted.selection)
        val deleted = identityInput(TextFieldValue("29 02 200", TextRange(9)), date = true)
        assertEquals("29 02 200", deleted.text)
        assertEquals(9, deleted.selection.end)
    }

    @Test fun documentFilteringAlsoKeepsSelection() {
        val value = identityInput(TextFieldValue("ab-1234567x", TextRange(3)), date = false)
        assertEquals("AB1234567", value.text)
        assertEquals(2, value.selection.end)
    }
}
