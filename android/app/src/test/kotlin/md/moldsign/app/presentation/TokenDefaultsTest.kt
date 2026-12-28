package md.moldsign.app.presentation

import androidx.test.core.app.ApplicationProvider
import md.moldsign.app.MoldSignApp
import md.moldsign.app.application.AppContainer
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test
import org.junit.runner.RunWith
import org.robolectric.RobolectricTestRunner

@RunWith(RobolectricTestRunner::class)
class TokenDefaultsTest {
    @Test fun oldOffDefaultMigratesOnceAndANewOptOutSurvives() {
        val app = ApplicationProvider.getApplicationContext<MoldSignApp>()
        val preferences = app.getSharedPreferences("settings", 0)
        preferences.edit().putBoolean("experimentalTokens", false).remove("nativeTokenDefaultsVersion").commit()
        val migrated = AppContainer(app, userDemoMode = true)
        assertTrue(migrated.experimentalTokens)
        migrated.experimentalTokens = false
        migrated.stop()
        val restored = AppContainer(app, userDemoMode = true)
        assertFalse(restored.experimentalTokens)
        restored.stop()
    }
}
