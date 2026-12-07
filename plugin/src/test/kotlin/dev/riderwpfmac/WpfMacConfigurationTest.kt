package dev.riderwpfmac

import com.intellij.execution.BeforeRunTask
import com.intellij.openapi.util.Key
import com.jetbrains.rider.build.tasks.BuildSolutionBeforeRunTaskProvider
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

/**
 * Plain JUnit: Rider's frontend services need a running ReSharper backend, so RunManager-level behaviour
 * (task list in the UI, debugging) is in docs/playtest-checklist.md.
 */
class WpfMacConfigurationTest {
    private class FakeTask(key: Key<FakeTask>) : BeforeRunTask<FakeTask>(key) {
        init { isEnabled = true }
    }

    private val factory = WpfMacConfigurationFactory(WpfMacConfigurationType())

    @Suppress("UNCHECKED_CAST")
    private fun taskFor(key: Key<*>) = FakeTask(key as Key<FakeTask>)

    @Test
    fun solutionBuildIsOffByDefault() {
        val task = taskFor(BuildSolutionBeforeRunTaskProvider.Companion.providerId)
        factory.configureBeforeRunTaskDefaults(BuildSolutionBeforeRunTaskProvider.Companion.providerId, task)
        assertFalse(task.isEnabled)
    }

    @Test
    fun otherTasksAreLeftAlone() {
        val task = taskFor(WpfMacBuildTaskProvider.ID)
        factory.configureBeforeRunTaskDefaults(WpfMacBuildTaskProvider.ID, task)
        assertTrue(task.isEnabled)
    }

    @Test
    fun factoryIdIsStableForSavedConfigurations() =
        assertTrue(factory.id == "WpfOnMac" && WpfMacConfigurationType().id == "WpfOnMac")
}
