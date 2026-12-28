package com.playscope.sdk;

import android.app.ActivityManager;
import android.content.Context;
import android.os.Build;
import android.os.PowerManager;
import android.os.StatFs;

import java.io.File;

public final class PlayScopeNativeMetrics
{
    private PlayScopeNativeMetrics() {}

    public static long getFreeMemoryMb(Context ctx)
    {
        try
        {
            ActivityManager am = (ActivityManager) ctx.getSystemService(Context.ACTIVITY_SERVICE);
            if (am == null) { return -1L; }
            ActivityManager.MemoryInfo mi = new ActivityManager.MemoryInfo();
            am.getMemoryInfo(mi);
            return mi.availMem / (1024L * 1024L);
        }
        catch (Throwable t)
        {
            return -1L;
        }
    }

    public static long getAvailableDiskMb(Context ctx)
    {
        try
        {
            File dir = ctx.getFilesDir();
            if (dir == null) { return -1L; }
            StatFs stat = new StatFs(dir.getAbsolutePath());
            long bytes = stat.getAvailableBlocksLong() * stat.getBlockSizeLong();
            return bytes / (1024L * 1024L);
        }
        catch (Throwable t)
        {
            return -1L;
        }
    }

    public static long getThermalState(Context ctx)
    {
        if (Build.VERSION.SDK_INT < Build.VERSION_CODES.Q) { return -1L; }
        try
        {
            PowerManager pm = (PowerManager) ctx.getSystemService(Context.POWER_SERVICE);
            if (pm == null) { return -1L; }
            return pm.getCurrentThermalStatus();
        }
        catch (Throwable t)
        {
            return -1L;
        }
    }
}
