plugins {
    id("com.android.application")
}

android {
    namespace = "br.com.algorithomus.android"
    compileSdk = 37

    defaultConfig {
        applicationId = "br.com.algorithomus.android"
        minSdk = 24
        targetSdk = 37
        versionCode = 11
        versionName = "1.0.10"
    }

    buildFeatures {
        buildConfig = true
    }

    flavorDimensions += "edition"
    productFlavors {
        create("android") {
            dimension = "edition"
            buildConfigField("boolean", "GOOGLEBOOK_EDITION", "false")
        }
        create("googlebook") {
            dimension = "edition"
            applicationIdSuffix = ".googlebook"
            versionNameSuffix = "-googlebook"
            buildConfigField("boolean", "GOOGLEBOOK_EDITION", "true")
        }
    }

    buildTypes {
        release {
            buildConfigField("boolean", "SCREENSHOT_CAPTURE_MODE", "false")
            // Shrink unreachable Android/library code and unused Android resources.
            // Web media, HTML, CSS, JavaScript and offline files remain untouched.
            isMinifyEnabled = true
            isShrinkResources = true
            proguardFiles(getDefaultProguardFile("proguard-android-optimize.txt"))
        }
        create("capture") {
            initWith(getByName("release"))
            versionNameSuffix = "-capture"
            isMinifyEnabled = false
            isShrinkResources = false
            buildConfigField("boolean", "SCREENSHOT_CAPTURE_MODE", "true")
            matchingFallbacks += listOf("release")
        }
    }

    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
}

dependencies {
    implementation("androidx.webkit:webkit:1.18.0")
}
