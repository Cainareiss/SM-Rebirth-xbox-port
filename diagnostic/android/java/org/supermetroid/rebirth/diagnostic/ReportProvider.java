package org.supermetroid.rebirth.diagnostic;

import android.content.ContentProvider;
import android.content.ContentValues;
import android.content.Intent;
import android.database.Cursor;
import android.net.Uri;
import android.os.Handler;
import android.os.Looper;
import android.os.ParcelFileDescriptor;
import java.io.FileNotFoundException;
import java.io.IOException;

/** Where the game, let write to it by {@link DiagnosticActivity}, hands over its files. The summary comes last, and ends the recording. */
public final class ReportProvider extends ContentProvider {
    static final String AUTHORITY = "org.supermetroid.rebirth.diagnostic";

    @Override
    public boolean onCreate() {
        return true;
    }

    @Override
    public ParcelFileDescriptor openFile(Uri uri, String mode) throws FileNotFoundException {
        String name = uri.getLastPathSegment();
        if (!Report.FRAMES.equals(name) && !Report.SUMMARY.equals(name))
            throw new FileNotFoundException("The report has no file " + uri);
        try {
            return ParcelFileDescriptor.open(Report.file(getContext(), name), ParcelFileDescriptor.parseMode(mode), new Handler(Looper.getMainLooper()), closed -> {
                if (!Report.SUMMARY.equals(name))
                    return;
                getContext().stopService(new Intent(getContext(), DeviceRecording.class));
                getContext().getContentResolver().notifyChange(uri, null);
            });
        } catch (FileNotFoundException exception) {
            throw exception;
        } catch (IOException exception) {
            throw (FileNotFoundException) new FileNotFoundException(uri + " could not be opened").initCause(exception);
        }
    }

    @Override
    public String getType(Uri uri) {
        return "application/octet-stream";
    }

    // The report is files alone: there is nothing to look up or change.

    @Override
    public Cursor query(Uri uri, String[] projection, String selection, String[] arguments, String order) {
        throw new UnsupportedOperationException();
    }

    @Override
    public Uri insert(Uri uri, ContentValues values) {
        throw new UnsupportedOperationException();
    }

    @Override
    public int update(Uri uri, ContentValues values, String selection, String[] arguments) {
        throw new UnsupportedOperationException();
    }

    @Override
    public int delete(Uri uri, String selection, String[] arguments) {
        throw new UnsupportedOperationException();
    }
}
