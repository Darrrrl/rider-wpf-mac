plugins {
    id("org.jetbrains.kotlin.jvm") version "2.2.0"
    id("org.jetbrains.intellij.platform") version "2.20.1"
}

group = "dev.riderwpfmac"
version = "0.1.0"

kotlin { jvmToolchain(21) }

repositories {
    mavenCentral()
    intellijPlatform { defaultRepositories() }
}

dependencies {
    intellijPlatform {
        local(providers.gradleProperty("riderPath"))
        testFramework(org.jetbrains.intellij.platform.gradle.TestFrameworkType.Platform)
    }
    testImplementation("junit:junit:4.13.2")
}

intellijPlatform {
    pluginConfiguration {
        ideaVersion { sinceBuild = "252" }
    }
    buildSearchableOptions = false
}

// The wpfmac CLI (host/WpfMac.Cli, framework-dependent) ships inside the plugin under wpfmac/.
val publishWpfMac by tasks.registering(Exec::class) {
    val out = layout.buildDirectory.dir("wpfmac")
    inputs.dir("../host/WpfMac.Cli").withPropertyName("cli")
    inputs.dir("../host/WpfMac.Snap").withPropertyName("snap")
    outputs.dir(out)
    commandLine("dotnet", "publish", "../host/WpfMac.Cli/WpfMac.Cli.csproj", "-c", "Release", "-o", out.get().asFile.path, "-nologo", "-v", "q")
}

tasks.prepareSandbox {
    from(publishWpfMac) { into(intellijPlatform.projectName.map { "$it/wpfmac" }) }
}

tasks.test {
    // Plain unit tests read sample projects from the repo.
    systemProperty("repo.root", rootDir.parentFile.path)
}
