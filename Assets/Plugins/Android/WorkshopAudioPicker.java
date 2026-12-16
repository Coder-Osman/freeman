package com.freeman.rhythmroom;

import android.app.Activity;
import android.content.ActivityNotFoundException;
import android.content.Intent;
import android.database.Cursor;
import android.net.Uri;
import android.os.Bundle;
import android.provider.OpenableColumns;
import java.io.File;
import java.io.FileOutputStream;
import java.io.FileInputStream;
import java.io.OutputStream;
import java.io.IOException;
import java.io.InputStream;
import java.util.Locale;
import java.util.concurrent.atomic.AtomicReference;
import org.json.JSONObject;

public final class WorkshopAudioPicker extends Activity {
    private static final int PICK_AUDIO = 1;
    private static final long MAX_BYTES = 128L * 1024 * 1024;
    private static final AtomicReference<String> result = new AtomicReference<>("");

    public static void open(Activity host, String folder) {
        result.set("");
        Intent request = new Intent(host, WorkshopAudioPicker.class);
        request.putExtra("folder", folder);
        host.runOnUiThread(() -> host.startActivity(request));
    }

    // The system picker grants access only to the selected document.
    public static void chart(Activity host, String file, boolean export) {
        result.set("");
        Intent request = new Intent(host, WorkshopAudioPicker.class);
        request.putExtra("chart", file);
        request.putExtra("export", export);
        host.runOnUiThread(() -> host.startActivity(request));
    }

    public static String consume() {
        return result.getAndSet("");
    }

    @Override public void onCreate(Bundle state) {
        super.onCreate(state);
        if (state != null) return;
        if (getIntent().getBooleanExtra("export", false)) {
            if (!pick(Intent.ACTION_CREATE_DOCUMENT)) finishWith("picker", "", "");
            return;
        }
        if (!pick(Intent.ACTION_OPEN_DOCUMENT) && !pick(Intent.ACTION_GET_CONTENT)) {
            finishWith("picker", "", "");
        }
    }

    private boolean pick(String action) {
        Intent chooser = new Intent(action);
        chooser.addCategory(Intent.CATEGORY_OPENABLE);
        if (Intent.ACTION_CREATE_DOCUMENT.equals(action)) {
            chooser.setType("application/json");
            chooser.putExtra(Intent.EXTRA_TITLE, "chart.json");
        } else chooser.setType(getIntent().hasExtra("chart") ? "*/*" : "audio/*");
        chooser.putExtra(Intent.EXTRA_LOCAL_ONLY, true);
        try {
            startActivityForResult(chooser, PICK_AUDIO);
            return true;
        } catch (ActivityNotFoundException unavailable) {
            return false;
        }
    }

    @Override protected void onActivityResult(int request, int code, Intent data) {
        super.onActivityResult(request, code, data);
        if (request != PICK_AUDIO) return;
        if (code != RESULT_OK || data == null || data.getData() == null) {
            finishWith("cancel", "", "");
            return;
        }
        Uri uri = data.getData();
        if (getIntent().hasExtra("chart")) {
            File file = new File(getIntent().getStringExtra("chart"));
            boolean export = getIntent().getBooleanExtra("export", false);
            new Thread(() -> transferChart(uri, file, export), "Freeman chart transfer").start();
            return;
        }
        String folder = getIntent().getStringExtra("folder");
        new Thread(() -> importAudio(uri, folder), "Freeman audio import").start();
    }

    private void transferChart(Uri uri, File file, boolean export) {
        try {
            try (InputStream source = export ? new FileInputStream(file) : getContentResolver().openInputStream(uri);
                 OutputStream sink = export ? getContentResolver().openOutputStream(uri, "wt") : new FileOutputStream(file)) {
                if (source == null || sink == null) throw new IOException("No file stream");
                byte[] buffer = new byte[32768];
                long size = 0;
                int count;
                while ((count = source.read(buffer)) != -1) {
                    size += count;
                    if (size > 16L * 1024 * 1024) throw new IOException("Chart too large");
                    sink.write(buffer, 0, count);
                }
                if (size == 0) throw new IOException("Empty chart");
            }
            finishWith(export ? "exported" : "imported", "", "");
        } catch (Exception error) {
            if (!export) file.delete();
            finishWith("transfer", "", "");
        }
    }

    private void importAudio(Uri uri, String folder) {
        File temporary = null;
        try {
            String name = displayName(uri);
            String extension = audioExtension(name, getContentResolver().getType(uri));
            if (extension.isEmpty()) {
                finishWith("format", "", "");
                return;
            }
            File destination = new File(folder, "audio." + extension);
            temporary = new File(folder, "audio.tmp");
            try (InputStream stream = getContentResolver().openInputStream(uri);
                 FileOutputStream output = new FileOutputStream(temporary)) {
                if (stream == null) throw new IOException("Empty document stream");
                long size = 0;
                byte[] buffer = new byte[64 * 1024];
                int count;
                while ((count = stream.read(buffer)) != -1) {
                    size += count;
                    if (size > MAX_BYTES) {
                        finishWith("size", "", "");
                        return;
                    }
                    output.write(buffer, 0, count);
                }
                if (size == 0) throw new IOException("Empty document");
                output.getFD().sync();
            }
            if (!temporary.renameTo(destination)) throw new IOException("Could not finish copy");
            finishWith("ok", name, destination.getName());
        } catch (Exception error) {
            finishWith("read", "", "");
        } finally {
            if (temporary != null) temporary.delete();
        }
    }

    private String displayName(Uri uri) {
        try (Cursor c = getContentResolver().query(uri, new String[]{OpenableColumns.DISPLAY_NAME},
                null, null, null)) {
            if (c != null && c.moveToFirst() && !c.isNull(0)) return c.getString(0);
        }
        return "音乐";
    }

    private static String audioExtension(String name, String mime) {
        String lower = name.toLowerCase(Locale.ROOT);
        if (lower.endsWith(".mp3") || "audio/mpeg".equals(mime)) return "mp3";
        if (lower.endsWith(".wav") || "audio/wav".equals(mime) || "audio/x-wav".equals(mime)) return "wav";
        if (lower.endsWith(".ogg") || "audio/ogg".equals(mime)) return "ogg";
        return "";
    }

    private void finishWith(String status, String name, String audio) {
        try {
            JSONObject json = new JSONObject();
            json.put("status", status);
            json.put("name", name);
            json.put("audio", audio);
            result.set(json.toString());
        } catch (Exception error) {
            result.set("{\"status\":\"read\"}");
        }
        runOnUiThread(this::finish);
    }
}
