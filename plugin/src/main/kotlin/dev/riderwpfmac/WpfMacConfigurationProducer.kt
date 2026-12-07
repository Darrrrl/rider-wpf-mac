package dev.riderwpfmac

import com.intellij.execution.actions.ConfigurationContext
import com.intellij.execution.actions.LazyRunConfigurationProducer
import com.intellij.execution.configurations.ConfigurationTypeUtil
import com.intellij.openapi.util.Ref
import com.intellij.psi.PsiElement
import com.jetbrains.rider.runtime.dotNetCore.DotNetCoreRuntimeType
import java.nio.file.Path

/** Offers "WPF on Mac: <Project>" from the context menu of any file inside a WPF project. */
class WpfMacConfigurationProducer : LazyRunConfigurationProducer<WpfMacConfiguration>() {
    override fun getConfigurationFactory() =
        ConfigurationTypeUtil.findConfigurationType(WpfMacConfigurationType::class.java).configurationFactories.single()

    override fun setupConfigurationFromContext(configuration: WpfMacConfiguration, context: ConfigurationContext, sourceElement: Ref<PsiElement>): Boolean {
        val csproj = projectFor(context) ?: return false
        configuration.name = "WPF on Mac: ${csproj.fileName.toString().removeSuffix(".csproj")}"
        configuration.parameters.workingDirectory = csproj.parent.toString()
        configuration.parameters.exePath = WpfMac.expectedDll(csproj).toString()
        configuration.parameters.runtimeType = DotNetCoreRuntimeType
        return true
    }

    override fun isConfigurationFromContext(configuration: WpfMacConfiguration, context: ConfigurationContext): Boolean {
        val csproj = projectFor(context) ?: return false
        return configuration.parameters.workingDirectory == csproj.parent.toString()
    }

    private fun projectFor(context: ConfigurationContext): Path? {
        val file = context.location?.virtualFile ?: context.psiLocation?.containingFile?.virtualFile ?: return null
        if (!file.isInLocalFileSystem) return null
        return WpfMac.findWpfProjectFor(file.toNioPath())
    }
}
