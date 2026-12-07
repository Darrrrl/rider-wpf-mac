package dev.riderwpfmac

import org.junit.Assert.assertTrue
import org.junit.Test

class SkeletonTest {
    @Test
    fun pluginIdMatchesDescriptor() {
        val xml = javaClass.classLoader.getResource("META-INF/plugin.xml")!!.readText()
        assertTrue(xml.contains("<id>${WpfMac.PLUGIN_ID}</id>"))
        assertTrue(xml.contains("<notificationGroup id=\"${WpfMac.NOTIFICATION_GROUP}\""))
    }
}
