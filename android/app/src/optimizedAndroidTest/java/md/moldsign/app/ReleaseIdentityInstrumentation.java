package md.moldsign.app;

import android.Manifest;
import android.accessibilityservice.AccessibilityServiceInfo;
import android.app.Activity;
import android.app.Instrumentation;
import android.content.Intent;
import android.content.pm.ApplicationInfo;
import android.graphics.Bitmap;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.graphics.Typeface;
import android.net.Uri;
import android.os.Bundle;
import android.os.SystemClock;
import android.provider.MediaStore;
import android.view.KeyEvent;
import android.view.accessibility.AccessibilityNodeInfo;
import android.view.accessibility.AccessibilityWindowInfo;
import java.io.File;
import java.io.FileOutputStream;
import java.io.PrintWriter;
import java.io.StringWriter;
import java.util.function.Predicate;

/** Tests the actual optimized UI without linking against renamed app or Kotlin classes.
 * The OS photo-picker result is a generated fixture; no personal photo, card or PIN is used. */
public final class ReleaseIdentityInstrumentation extends Instrumentation {
    private Activity activity;

    @Override public void onCreate(Bundle arguments) { super.onCreate(arguments); start(); }

    @Override public void onStart() {
        Bundle result = new Bundle();
        File fixture = null;
        ActivityMonitor picker = null;
        try {
            String pkg = getTargetContext().getPackageName();
            check(pkg.endsWith(".nfctest"), "Separate test install required");
            check((getTargetContext().getApplicationInfo().flags & ApplicationInfo.FLAG_DEBUGGABLE) == 0,
                "Optimized Release required");
            AccessibilityServiceInfo service = getUiAutomation().getServiceInfo();
            service.flags |= AccessibilityServiceInfo.FLAG_REPORT_VIEW_IDS | AccessibilityServiceInfo.FLAG_RETRIEVE_INTERACTIVE_WINDOWS;
            getUiAutomation().setServiceInfo(service);
            getUiAutomation().grantRuntimePermission(pkg, Manifest.permission.CAMERA);
            // This isolated install has no user data. Exercise the normal navigation after disclosure.
            getTargetContext().getSharedPreferences("public_information", 0).edit()
                .putBoolean("independence_notice_v1", true).commit();
            Intent launch = getTargetContext().getPackageManager().getLaunchIntentForPackage(pkg);
            check(launch != null, "Launcher missing");
            launch.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK | Intent.FLAG_ACTIVITY_CLEAR_TASK);
            activity = startActivitySync(launch);
            clickId("nav.settings");
            clickId("card.savedPins");
            clickText(text("eidui_add"));
            clickId("identity.manual");
            typeDate("identity.input.2", "29022000", "29 02 2000");
            typeDate("identity.input.3", "17122035", "17 12 2035");
            for (AccessibilityWindowInfo window : getUiAutomation().getWindows()) {
                if (window.getType() == AccessibilityWindowInfo.TYPE_INPUT_METHOD) {
                    sendKeyDownUpSync(KeyEvent.KEYCODE_BACK);
                    break;
                }
            }
            clickText(text("eidui_entry_change"));
            for (int i = 0; i < 2; i++) {
                clickId("identity.camera");
                await(n -> text("eidui_position").contentEquals(n.getText() == null ? "" : n.getText()), false);
                // Include asynchronous camera binding and the first recognition frames.
                SystemClock.sleep(1200);
                check(find(n -> text("eidui_position").contentEquals(n.getText() == null ? "" : n.getText())) != null,
                    "Camera did not remain open");
                clickText(text("action_cancel"));
            }
            fixture = makePhoto();
            Uri uri = Uri.parse("content://" + pkg + ".protected-files/protected/" + fixture.getName());
            final Uri photo = uri;
            picker = new ActivityMonitor() {
                @Override public ActivityResult onStartActivity(Intent intent) {
                    String action = intent.getAction();
                    if (MediaStore.ACTION_PICK_IMAGES.equals(action) || Intent.ACTION_OPEN_DOCUMENT.equals(action)
                            || Intent.ACTION_GET_CONTENT.equals(action)
                            || "androidx.activity.result.contract.action.PICK_IMAGES".equals(action)) {
                        return new ActivityResult(Activity.RESULT_OK, new Intent().setData(photo)
                            .addFlags(Intent.FLAG_GRANT_READ_URI_PERMISSION));
                    }
                    return null;
                }
            };
            addMonitor(picker);
            clickId("identity.choose");
            check(picker.getHits() > 0, "Photo picker was not intercepted");
            assertField("identity.input.1", "A12345678");
            assertField("identity.input.2", "12 12 1995");
            assertField("identity.input.3", "17 12 2035");
            result.putString("result", "PASS: optimized identity UI. Both dates typed in order; camera opened twice; bundled OCR read synthetic TD1 rows. No card operation.");
            finish(Activity.RESULT_OK, result);
        } catch (Throwable error) {
            StringWriter trace = new StringWriter();
            error.printStackTrace(new PrintWriter(trace));
            result.putString("result", "FAIL: " + error.getClass().getSimpleName() + ": " + error.getMessage());
            result.putString("stack", trace.toString());
            finish(Activity.RESULT_CANCELED, result);
        } finally {
            if (picker != null) removeMonitor(picker);
            if (fixture != null) fixture.delete();
            if (activity != null) runOnMainSync(() -> activity.finish());
        }
    }

    private String text(String key) {
        int id = getTargetContext().getResources().getIdentifier(key, "string", getTargetContext().getPackageName());
        check(id != 0, "Missing resource " + key);
        return activity.getString(id);
    }

    private AccessibilityNodeInfo find(Predicate<AccessibilityNodeInfo> condition) {
        getUiAutomation().clearCache();
        return find(getUiAutomation().getRootInActiveWindow(), condition);
    }

    private AccessibilityNodeInfo find(AccessibilityNodeInfo node, Predicate<AccessibilityNodeInfo> condition) {
        if (node == null) return null;
        if (node.isVisibleToUser() && condition.test(node)) return node;
        for (int i = 0; i < node.getChildCount(); i++) {
            AccessibilityNodeInfo found = find(node.getChild(i), condition);
            if (found != null) return found;
        }
        return null;
    }

    private AccessibilityNodeInfo await(Predicate<AccessibilityNodeInfo> condition, boolean scroll) {
        long end = SystemClock.uptimeMillis() + 15000;
        while (SystemClock.uptimeMillis() < end) {
            AccessibilityNodeInfo found = find(condition);
            if (found != null) return found;
            if (scroll) {
                AccessibilityNodeInfo scroller = find(n -> n.isScrollable());
                if (scroller != null) scroller.performAction(AccessibilityNodeInfo.ACTION_SCROLL_FORWARD);
            }
            SystemClock.sleep(100);
        }
        throw new AssertionError("Expected control was not visible");
    }

    private void clickId(String id) {
        try { click(await(n -> id.equals(n.getViewIdResourceName()), true)); }
        catch (AssertionError error) { throw new AssertionError("Missing action " + id, error); }
    }

    private void clickText(String value) {
        try { click(await(n -> value.contentEquals(n.getText() == null ? "" : n.getText()), true)); }
        catch (AssertionError error) { throw new AssertionError("Missing action " + value, error); }
    }

    private void click(AccessibilityNodeInfo node) {
        while (node != null && !node.isClickable()) node = node.getParent();
        check(node != null && node.isEnabled(), "Control is not enabled");
        check(node.performAction(AccessibilityNodeInfo.ACTION_CLICK), "Click rejected");
        waitForIdleSync();
        try { getUiAutomation().waitForIdle(200, 5000); }
        catch (java.util.concurrent.TimeoutException error) { throw new AssertionError("UI did not settle", error); }
    }

    private void typeDate(String id, String digits, String expected) {
        clickId(id);
        for (char digit : digits.toCharArray()) {
            sendKeyDownUpSync(KeyEvent.KEYCODE_0 + digit - '0');
            waitForIdleSync();
        }
        AccessibilityNodeInfo field = assertField(id, expected);
        check(field.getTextSelectionStart() == expected.length() && field.getTextSelectionEnd() == expected.length(),
            "Date cursor moved backwards");
    }

    private AccessibilityNodeInfo assertField(String id, String value) {
        return await(n -> id.equals(n.getViewIdResourceName()) && value.contentEquals(n.getText() == null ? "" : n.getText()), true);
    }

    private File makePhoto() throws Exception {
        String number = "A12345678", birth = "951212", expiry = "351217";
        String first = "IDMDA" + number + digit(number) + "1234567891234<<";
        String dates = birth + digit(birth) + "F" + expiry + digit(expiry);
        String filler = "<<<<<<<<<<<";
        String second = dates + "MDA" + filler + digit(first.substring(5) + dates.substring(0, 7) + dates.substring(8) + filler);
        Bitmap image = Bitmap.createBitmap(1280, 384, Bitmap.Config.ARGB_8888);
        File directory = new File(getTargetContext().getFilesDir(), "protected");
        check(directory.isDirectory() || directory.mkdirs(), "Fixture directory unavailable");
        File photo = File.createTempFile("synthetic-ocr-", ".png", directory);
        try {
            Canvas canvas = new Canvas(image);
            canvas.drawColor(Color.WHITE);
            Paint paint = new Paint(Paint.ANTI_ALIAS_FLAG);
            paint.setTypeface(Typeface.MONOSPACE); paint.setTextSize(60); paint.setColor(Color.BLACK);
            String[] rows = { first, second, "TEST<<SAMPLE<<<<<<<<<<<<<<<<<<<" };
            for (int i = 0; i < rows.length; i++) canvas.drawText(rows[i], 80, 116 + 94 * i, paint);
            try (FileOutputStream output = new FileOutputStream(photo)) { check(image.compress(Bitmap.CompressFormat.PNG, 100, output), "Fixture encoding failed"); }
            return photo;
        } finally { image.recycle(); }
    }

    private static char digit(String text) {
        int sum = 0; int[] weights = {7, 3, 1};
        for (int i = 0; i < text.length(); i++) {
            char c = text.charAt(i);
            int value = c >= '0' && c <= '9' ? c - '0' : c >= 'A' && c <= 'Z' ? c - 'A' + 10 : 0;
            sum += value * weights[i % 3];
        }
        return (char) ('0' + sum % 10);
    }

    private static void check(boolean condition, String message) { if (!condition) throw new AssertionError(message); }
}
