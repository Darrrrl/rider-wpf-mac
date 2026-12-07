package dev.riderwpfmac

import org.junit.Assert.assertEquals
import org.junit.Test

class SkeletonTest {
    @Test
    fun pluginIdMatchesDescriptor() {
        val xml = javaClass.classLoader.getResource("META-INF/plugin.xml")!!.readText()
        assertEquals(true, xml.contains("<id>${WpfMac.PLUGIN_ID}</id>"))
    }
}
