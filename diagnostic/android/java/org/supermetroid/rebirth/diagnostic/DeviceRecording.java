package org.supermetroid.rebirth.diagnostic;

import android.app.Notification;
import android.app.NotificationChannel;
import android.app.NotificationManager;
import android.app.Service;
import android.content.Intent;
import android.content.IntentFilter;
import android.os.BatteryManager;
import android.os.Build;
import android.os.Handler;
import android.os.HandlerThread;
import android.os.IBinder;
import android.os.PowerManager;
import java.io.File;
import java.io.IOException;
import java.io.PrintWriter;
import java.nio.file.Files;
import java.time.LocalTime;
import java.time.format.DateTimeFormatter;

/**
 * Records the device while the game plays, once a second: how hot Android says it is, its battery's warmth and the speed
 * of every core, which tell a game that is slow from a device that slowed itself down. It stands where the Windows
 * diagnostic's recording of the processor does, which Android lets no app make.
 */
public final class DeviceRecording extends Service {
    private static final int EVERY_MS = 1000, NOTIFICATION = 1;
    private static final String CHANNEL = "recording";
    private static final DateTimeFormatter TIME = DateTimeFormatter.ofPattern("HH:mm:ss.SSS");

    private final int cores = new File("/sys/devices/system/cpu").list((folder, name) -> name.matches("cpu\\d+")).length;
    private HandlerThread thread;
    private PrintWriter out;

    @Override
    public int onStartCommand(Intent intent, int flags, int id) {
        getSystemService(NotificationManager.class).createNotificationChannel(
            new NotificationChannel(CHANNEL, getString(R.string.app), NotificationManager.IMPORTANCE_LOW));
        startForeground(NOTIFICATION, new Notification.Builder(this, CHANNEL)
            .setSmallIcon(android.R.drawable.ic_menu_recent_history)
            .setContentTitle(getString(R.string.recording))
            .build());
        stopRecording();
        try {
            out = new PrintWriter(Report.file(this, Report.DEVICE), "UTF-8");
        } catch (IOException exception) {
            throw new IllegalStateException("The device's recording could not be begun.", exception);
        }

        out.println("# " + Build.MANUFACTURER + " " + Build.MODEL + ", " + processor() + ", Android " + Build.VERSION.RELEASE);
        StringBuilder columns = new StringBuilder("time,thermal_status,battery_c");
        for (int core = 0; core < cores; core++)
            columns.append(",cpu").append(core).append("_mhz");
        out.println(columns);
        thread = new HandlerThread("DeviceRecording");
        thread.start();
        Handler handler = new Handler(thread.getLooper());
        handler.post(new Runnable() {
            @Override
            public void run() {
                out.println(sample());
                out.flush();
                handler.postDelayed(this, EVERY_MS);
            }
        });
        return START_NOT_STICKY;
    }

    /** The processor's maker and name, which Android gives from version 12; before, the board's. */
    private static String processor() {
        return Build.VERSION.SDK_INT >= Build.VERSION_CODES.S ? Build.SOC_MANUFACTURER + " " + Build.SOC_MODEL : Build.BOARD;
    }

    /** One row: a value this device does not tell is left empty. */
    private String sample() {
        StringBuilder row = new StringBuilder(LocalTime.now().format(TIME)).append(',');
        if (Build.VERSION.SDK_INT >= Build.VERSION_CODES.Q)
            row.append(getSystemService(PowerManager.class).getCurrentThermalStatus());
        Intent battery = registerReceiver(null, new IntentFilter(Intent.ACTION_BATTERY_CHANGED));
        row.append(',');
        if (battery != null && battery.hasExtra(BatteryManager.EXTRA_TEMPERATURE))
            row.append(battery.getIntExtra(BatteryManager.EXTRA_TEMPERATURE, 0) / 10.0);
        for (int core = 0; core < cores; core++)
            row.append(',').append(megahertz(core));
        return row.toString();
    }

    /** A core's speed now, empty for one that is off or that the maker lets no app read. */
    private static String megahertz(int core) {
        try {
            String kilohertz = new String(Files.readAllBytes(new File("/sys/devices/system/cpu/cpu" + core + "/cpufreq/scaling_cur_freq").toPath())).trim();
            return String.valueOf(Long.parseLong(kilohertz) / 1000);
        } catch (IOException notTold) {
            return "";
        }
    }

    private void stopRecording() {
        if (thread == null)
            return;
        thread.quit();
        try {
            thread.join();
        } catch (InterruptedException exception) {
            throw new IllegalStateException(exception);
        }
        out.close();
        thread = null;
    }

    @Override
    public void onDestroy() {
        stopRecording();
        super.onDestroy();
    }

    /** The player swiped the app away: nothing is left to record for. */
    @Override
    public void onTaskRemoved(Intent root) {
        stopSelf();
    }

    @Override
    public IBinder onBind(Intent intent) {
        return null;
    }
}
