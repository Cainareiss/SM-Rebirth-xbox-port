package org.supermetroid.rebirth.diagnostic;

import android.content.Context;
import android.net.Uri;
import java.io.File;
import java.io.IOException;
import java.io.OutputStream;
import java.nio.file.Files;
import java.util.zip.ZipEntry;
import java.util.zip.ZipOutputStream;

/** The last run's report: the game's two files and the device's, in this app's own folder until the player saves them. */
final class Report {
    /** What the game writes: every frame, and after it the summary, which is there only once the run is over. */
    static final String FRAMES = "frames.csv", SUMMARY = "summary.txt";

    /** What this app writes meanwhile ({@link DeviceRecording}). */
    static final String DEVICE = "device.csv";

    private static final String[] ALL = {SUMMARY, FRAMES, DEVICE};

    private Report() {}

    static File file(Context context, String name) {
        return new File(folder(context), name);
    }

    /** The address the game writes its file of this name to. */
    static Uri address(String name) {
        return new Uri.Builder().scheme("content").authority(ReportProvider.AUTHORITY).appendPath(name).build();
    }

    static boolean isBegun(Context context) {
        return folder(context).exists();
    }

    static boolean isWhole(Context context) {
        return file(context, SUMMARY).length() > 0;
    }

    /** Makes way for a new run's. */
    static void clear(Context context) throws IOException {
        Files.createDirectories(folder(context).toPath());
        for (String name : ALL)
            Files.deleteIfExists(file(context, name).toPath());
    }

    /** Writes the report's files into one zip. */
    static void pack(Context context, OutputStream out) throws IOException {
        try (ZipOutputStream zip = new ZipOutputStream(out)) {
            for (String name : ALL) {
                zip.putNextEntry(new ZipEntry(name));
                Files.copy(file(context, name).toPath(), zip);
                zip.closeEntry();
            }
        }
    }

    private static File folder(Context context) {
        return new File(context.getFilesDir(), "run");
    }
}
