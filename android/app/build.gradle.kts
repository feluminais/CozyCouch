plugins {
    alias(libs.plugins.android.application)
    alias(libs.plugins.kotlin.compose)
    alias(libs.plugins.kotlin.serialization)
    alias(libs.plugins.ksp)
}

kotlin {
    explicitApi()
    compilerOptions {
        allWarningsAsErrors.set(true)
    }
}

// The samples the desktop's tests write: tests/fixtures at the repository root.
val fixtures: File = rootProject.projectDir.resolve("../tests/fixtures").canonicalFile
val manifest: File = file("src/main/AndroidManifest.xml")
val versions: File = rootProject.file("gradle/libs.versions.toml")

// The thresholds the server judges watch-together members by, which PartyRules.kt copies.
val partyRules: File = rootProject.projectDir.resolve("../src/ReelCabin.Core/Party/PartyRules.cs").canonicalFile

extensions.configure<com.android.build.api.dsl.ApplicationExtension> {
    namespace = "io.github.feluminais.reelcabin"
    compileSdk = libs.versions.android.compileSdk.get().toInt()

    defaultConfig {
        applicationId = "io.github.feluminais.reelcabin"
        minSdk = libs.versions.android.minSdk.get().toInt()
        targetSdk = libs.versions.android.targetSdk.get().toInt()
        // Up by one with every APK, never reused: Android skips an update whose code it already has.
        versionCode = 1
        versionName = "0.1.0"
    }

    buildFeatures {
        compose = true
    }

    buildTypes {
        getByName("release") {
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"), "proguard-rules.pro")
        }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }

    packaging {
        resources {
            excludes += "/META-INF/{AL2.0,LGPL2.1}"
        }
        // Compose's one native library comes stripped already, and stripping it again needs an NDK this build doesn't use.
        jniLibs {
            keepDebugSymbols += "**/libandroidx.graphics.path.so"
        }
    }

    testOptions {
        unitTests {
            // core/Log.kt calls android.util.Log, which the JVM's stub jar would otherwise throw from.
            isReturnDefaultValues = true
            all {
                it.systemProperty("reelcabin.fixtures", fixtures.path)
                it.inputs.dir(fixtures)
                // For the check that a target which enforces the local network ask declares it.
                it.systemProperty("reelcabin.manifest", manifest.path)
                it.systemProperty("reelcabin.versions", versions.path)
                it.inputs.file(manifest)
                it.inputs.file(versions)
                it.systemProperty("reelcabin.partyRules", partyRules.path)
                it.inputs.file(partyRules)
            }
        }
    }

    lint {
        abortOnError = true
        warningsAsErrors = true
        checkDependencies = false
        disable += setOf(
            // Versions are pinned in libs.versions.toml, each with its reason; moving one is a change of its own.
            "GradleDependency",
            "NewerVersionAvailable",
            "AndroidGradlePluginVersion",
            // targetSdk is the newest platform installed on the build machine; 37 needs that platform first.
            "OldTargetApi",
            // The launcher icon comes with the release build.
            "MissingApplicationIcon",
        )
    }
}

dependencies {
    implementation(libs.androidx.core.ktx)
    implementation(libs.androidx.activity.compose)
    implementation(libs.androidx.lifecycle.viewmodel.compose)
    implementation(libs.androidx.lifecycle.runtime.compose)
    implementation(libs.androidx.lifecycle.process)
    implementation(platform(libs.compose.bom))
    implementation(libs.compose.ui)
    implementation(libs.compose.ui.tooling.preview)
    implementation(libs.compose.material3)
    implementation(libs.compose.material.icons.extended)
    implementation(libs.androidx.navigation.compose)
    implementation(libs.coil.compose.core)
    implementation(libs.kotlinx.coroutines.android)
    implementation(libs.kotlinx.serialization.json)
    implementation(libs.okhttp)
    implementation(libs.bouncycastle.prov)
    implementation(libs.libmpv)
    implementation(libs.room.runtime)
    ksp(libs.room.compiler)
    debugImplementation(libs.compose.ui.tooling)

    testImplementation(libs.junit)
    testImplementation(libs.kotlin.test.junit)
    testImplementation(libs.kotlinx.coroutines.test)
    testImplementation(libs.okhttp.mockwebserver)
    testImplementation(libs.okhttp.tls)
}
