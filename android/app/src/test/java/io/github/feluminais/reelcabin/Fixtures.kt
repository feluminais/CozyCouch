package io.github.feluminais.reelcabin

import kotlinx.serialization.json.Json
import kotlinx.serialization.json.JsonObject
import kotlinx.serialization.json.jsonObject
import java.io.File

/** The samples the desktop's tests write to tests/fixtures, which the build hands the tests as a system property. */
internal object Fixtures {
    val root: File = File(checkNotNull(System.getProperty("reelcabin.fixtures")) { "reelcabin.fixtures isn't set." })

    fun file(path: String): File = File(root, path)

    fun json(path: String): JsonObject = Json.parseToJsonElement(file(path).readText()).jsonObject
}
