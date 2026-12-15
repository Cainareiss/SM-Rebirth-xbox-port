package org.supermetroid.rebirth.diagnostic;

import android.app.Activity;
import android.content.Intent;
import android.content.pm.PackageInfo;
import android.content.pm.PackageManager;
import android.database.ContentObserver;
import android.net.Uri;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.provider.DocumentsContract;
import android.util.Log;
import android.view.View;
import android.widget.Button;
import android.widget.TextView;
import java.io.IOException;
import java.io.OutputStream;
import java.text.SimpleDateFormat;
import java.util.Date;
import java.util.Locale;

/**
 * The frame-time diagnostic for Android (#4942), an app of its own as the Windows one is a program of its own. It starts
 * the player's installed game, which plays its demos with their settings and mods, times every frame, hands its report to
 * {@link ReportProvider} and closes; {@link DeviceRecording} records the device meanwhile. The player is then told what
 * is to be saved and what that allows, and only after that asked by Android where.
 */
public final class DiagnosticActivity extends Activity {
    private static final String TAG = "RebirthDiagnostic", GAME = "org.supermetroid.rebirth";

    /** The extra that asks the game for a diagnostic run, and says where its files go: the engine's AndroidDiagnostic.Extra. */
    private static final String DIAGNOSE = "diagnose";

    /** Has Godot start a game that is already open again, as it is asked now: GodotActivity.EXTRA_NEW_LAUNCH. */
    private static final String NEW_LAUNCH = "new_launch_requested";

    private static final int SAVE = 1;

    /** The game may hand over its report after the player is back here. */
    private final ContentObserver arrival = new ContentObserver(new Handler(Looper.getMainLooper())) {
        @Override
        public void onChange(boolean self) {
            show();
        }
    };

    private TextView words;
    private Button save, start;

    @Override
    protected void onCreate(Bundle state) {
        super.onCreate(state);
        setContentView(R.layout.diagnostic);
        words = findViewById(R.id.words);
        save = findViewById(R.id.save);
        start = findViewById(R.id.start);
        save.setOnClickListener(view -> askWhere());
        start.setOnClickListener(view -> startRun());
        getContentResolver().registerContentObserver(Report.address(Report.SUMMARY), false, arrival);
        show();
    }

    @Override
    protected void onDestroy() {
        getContentResolver().unregisterContentObserver(arrival);
        super.onDestroy();
    }

    /** Back from the game, or opened again: what there is of a report decides what is said. */
    @Override
    protected void onRestart() {
        super.onRestart();
        show();
    }

    private void show() {
        boolean whole = Report.isWhole(this), begun = Report.isBegun(this);
        words.setText(whole ? R.string.ready : begun ? R.string.unfinished : R.string.intro);
        save.setVisibility(whole ? View.VISIBLE : View.GONE);
        start.setText(begun ? R.string.again : R.string.start);
        (whole ? save : start).requestFocus();
    }

    private void startRun() {
        try {
            PackageInfo game = getPackageManager().getPackageInfo(GAME, 0), self = getPackageManager().getPackageInfo(getPackageName(), 0);
            if (game.versionCode < self.versionCode) {
                words.setText(getString(R.string.old, game.versionName, self.versionName));
                return;
            }
        } catch (PackageManager.NameNotFoundException none) {
            words.setText(R.string.missing);
            return;
        }

        try {
            Report.clear(this);
        } catch (IOException exception) {
            fail(exception);
            return;
        }

        for (String name : new String[] {Report.FRAMES, Report.SUMMARY})
            grantUriPermission(GAME, Report.address(name), Intent.FLAG_GRANT_WRITE_URI_PERMISSION);
        startForegroundService(new Intent(this, DeviceRecording.class));
        // Kept out of the recent apps, from where it would be started as a diagnostic again.
        startActivity(getPackageManager().getLaunchIntentForPackage(GAME)
            .addFlags(Intent.FLAG_ACTIVITY_EXCLUDE_FROM_RECENTS)
            .putExtra(DIAGNOSE, "content://" + ReportProvider.AUTHORITY)
            .putExtra(NEW_LAUNCH, true));
    }

    /** Android's own screen for where a file goes, opened on Downloads: it lets this app write that one file. */
    private void askWhere() {
        Uri downloads = DocumentsContract.buildDocumentUri("com.android.externalstorage.documents", "primary:Download");
        String made = new SimpleDateFormat("yyyy-MM-dd_HH-mm-ss", Locale.ROOT).format(new Date(Report.file(this, Report.SUMMARY).lastModified()));
        startActivityForResult(new Intent(Intent.ACTION_CREATE_DOCUMENT)
            .addCategory(Intent.CATEGORY_OPENABLE)
            .setType("application/zip")
            .putExtra(Intent.EXTRA_TITLE, "diagnostic-" + made + ".zip")
            .putExtra(DocumentsContract.EXTRA_INITIAL_URI, downloads), SAVE);
    }

    @Override
    protected void onActivityResult(int request, int result, Intent data) {
        if (request != SAVE || result != RESULT_OK)
            return;
        try (OutputStream out = getContentResolver().openOutputStream(data.getData(), "wt")) {
            Report.pack(this, out);
        } catch (IOException exception) {
            fail(exception);
            return;
        }
        words.setText(R.string.saved);
    }

    private void fail(Exception exception) {
        Log.e(TAG, "The diagnostic failed.", exception);
        words.setText(getString(R.string.failed, exception.toString()));
    }
}
