plugins {
    id("org.jetbrains.kotlin.jvm") version "2.5.0"
    id("org.jetbrains.intellij.platform") version "2.20.1"
}

group = "dev.riderwpfmac"
version = "0.1.1"

kotlin {
    jvmToolchain(25)
    // use JVM default methods instead of generated bridges, which the Plugin Verifier reports as internal API use
    compilerOptions { jvmDefault.set(org.jetbrains.kotlin.gradle.dsl.JvmDefaultMode.NO_COMPATIBILITY) }
}

repositories {
    mavenCentral()
    intellijPlatform { defaultRepositories() }
}

dependencies {
    intellijPlatform {
        local(providers.gradleProperty("riderPath"))
        bundledModule("intellij.rider.debugger.shared")
        bundledModule("intellij.platform.debugger")
        testFramework(org.jetbrains.intellij.platform.gradle.TestFrameworkType.Platform)
        pluginVerifier()
    }
    testImplementation("junit:junit:4.13.2")
}

intellijPlatform {
    pluginConfiguration {
        ideaVersion { sinceBuild = "252" }
    }
    buildSearchableOptions = false
    // Plugin Verifier against the Rider this plugin is built for (binary compatibility, missing classes, internal API).
    pluginVerification {
        ides { local(file(providers.gradleProperty("riderPath").get())) }
    }
}

// The wpfmac CLI (host/WpfMac.Cli, framework-dependent) ships inside the plugin under wpfmac/.
val publishWpfMac = tasks.register<Exec>("publishWpfMac") {
    val out = layout.buildDirectory.dir("wpfmac")
    inputs.dir("../host/WpfMac.Cli").withPropertyName("cli")
    inputs.dir("../host/WpfMac.Snap").withPropertyName("snap")
    outputs.dir(out)
    commandLine("dotnet", "publish", "../host/WpfMac.Cli/WpfMac.Cli.csproj", "-c", "Release", "-o", out.get().asFile.path, "-nologo", "-v", "q")
}

// The designer host (host/Host, a LibreWPF app) ships under host/. LibreWPF copies the natives of one RID only, so
// each platform gets its own zip: -PhostRid=linux-x64 builds the Linux one (cross-builds fine from a Mac).
val hostRid = providers.gradleProperty("hostRid").orNull
val buildDesignerHost = tasks.register<Exec>("buildDesignerHost") {
    val out = layout.buildDirectory.dir(if (hostRid == null) "host" else "host-$hostRid")
    inputs.dir("../host/Host").withPropertyName("host")
    inputs.dir("../host/WpfMac.Snap").withPropertyName("snap")
    inputs.property("hostRid", hostRid ?: "")
    outputs.dir(out)
    commandLine(listOf("dotnet", "build", "../host/Host/Host.csproj", "-c", "Release", "-o", out.get().asFile.path, "-nologo", "-v", "q") +
        (hostRid?.let { listOf("-r", it, "--self-contained", "false") } ?: emptyList()))
}

if (hostRid != null) tasks.buildPlugin { archiveClassifier.set(hostRid) }

tasks.prepareSandbox {
    from(publishWpfMac) { into(intellijPlatform.projectName.map { "$it/wpfmac" }) }
    // static archives are link-time inputs only; license notices (*.txt) stay
    from(buildDesignerHost) { into(intellijPlatform.projectName.map { "$it/host" }); exclude("**/*.a") }
    from("licenses") { into(intellijPlatform.projectName.map { "$it/licenses" }) }
}

tasks.test {
    // Plain unit tests read sample projects from the repo.
    systemProperty("repo.root", rootDir.parentFile.path)
}
