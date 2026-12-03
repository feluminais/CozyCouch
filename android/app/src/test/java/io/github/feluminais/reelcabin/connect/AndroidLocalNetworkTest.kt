package io.github.feluminais.reelcabin.connect

import org.junit.Test
import org.w3c.dom.Element
import java.io.File
import javax.xml.parsers.DocumentBuilderFactory
import kotlin.test.assertNotNull
import kotlin.test.assertNull

class AndroidLocalNetworkTest {
    // AndroidLocalNetwork asks from target 37 on, and Android refuses to ask for a permission the manifest leaves out.
    @Test
    fun TargetThatEnforcesTheAsk_DeclaresThePermission() {
        val target = targetSdk(File(checkNotNull(System.getProperty("reelcabin.versions"))).readText())
        val manifest = File(checkNotNull(System.getProperty("reelcabin.manifest"))).readText()

        assertNull(missing(target, manifest))
    }

    @Test
    fun Check_CatchesATarget37ManifestWithoutThePermission() {
        val without = manifest("android.permission.INTERNET")
        val with = manifest("android.permission.INTERNET", AndroidLocalNetwork.PERMISSION)

        assertNotNull(missing(37, without))
        assertNull(missing(37, with))
        assertNull(missing(36, without))
    }

    private fun targetSdk(catalog: String): Int =
        checkNotNull(Regex("""(?m)^android-targetSdk\s*=\s*"(\d+)"""").find(catalog)) { "No android-targetSdk in the catalog." }
            .groupValues[1].toInt()

    /** What to add, or null when nothing is missing. */
    private fun missing(target: Int, manifest: String): String? {
        if (target < ENFORCED_FROM) return null
        val document = DocumentBuilderFactory.newInstance().newDocumentBuilder().parse(manifest.byteInputStream())
        val permissions = document.getElementsByTagName("uses-permission")
        val declared = (0 until permissions.length).any {
            (permissions.item(it) as Element).getAttribute("android:name") == AndroidLocalNetwork.PERMISSION
        }
        return if (declared) {
            null
        } else {
            "targetSdk is $target, where Android asks before local network access: add " +
                "<uses-permission android:name=\"${AndroidLocalNetwork.PERMISSION}\" /> to app/src/main/AndroidManifest.xml."
        }
    }

    private fun manifest(vararg permissions: String): String =
        """<manifest xmlns:android="http://schemas.android.com/apk/res/android">""" +
            permissions.joinToString("") { """<uses-permission android:name="$it" />""" } +
            "</manifest>"

    private companion object {
        const val ENFORCED_FROM = 37
    }
}
