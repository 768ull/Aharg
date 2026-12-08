plugins {
    id("com.android.application")
}
android {
    namespace = "br.com.algorithomus.android"
    compileSdk = 37
    defaultConfig {
        applicationId = "br.com.algorithomus.android"
        minSdk = 23
        targetSdk = 37
        versionCode = 1
        versionName = "1.0.0"
    }
    buildTypes { release { isMinifyEnabled = false } }
    compileOptions {
        sourceCompatibility = JavaVersion.VERSION_17
        targetCompatibility = JavaVersion.VERSION_17
    }
}
dependencies {
    implementation("androidx.webkit:webkit:1.18.0")
}
