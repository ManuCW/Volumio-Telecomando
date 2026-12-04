package it.volumio.telecomando;

import android.app.Activity;
import android.content.Context;
import android.content.SharedPreferences;
import android.graphics.Color;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.media.AudioManager;
import android.media.ToneGenerator;
import android.os.Build;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.os.VibrationEffect;
import android.os.Vibrator;
import android.text.InputType;
import android.view.Gravity;
import android.view.HapticFeedbackConstants;
import android.view.View;
import android.view.inputmethod.EditorInfo;
import android.view.inputmethod.InputMethodManager;
import android.widget.Button;
import android.widget.CheckBox;
import android.widget.EditText;
import android.widget.LinearLayout;
import android.widget.ScrollView;
import android.widget.TextView;

import org.json.JSONObject;

import java.io.ByteArrayOutputStream;
import java.io.InputStream;
import java.net.HttpURLConnection;
import java.net.Inet4Address;
import java.net.InetAddress;
import java.net.NetworkInterface;
import java.net.URL;
import java.util.Collections;
import java.util.concurrent.ExecutorCompletionService;
import java.util.concurrent.ExecutorService;
import java.util.concurrent.Executors;

/**
 * Telecomando Volumio: trova Volumio sulla rete Wi-Fi e lo comanda
 * (play/pausa, stop, avanti, indietro, volume) con vibrazione e, a scelta,
 * un bip a ogni tocco. Usa l'API REST di Volumio: http://INDIRIZZO/api/v1/...
 */
public class MainActivity extends Activity {

    private static final int BG = Color.rgb(20, 20, 24);
    private static final int CARD = Color.rgb(50, 50, 58);
    private static final int ACCENT = Color.rgb(90, 200, 130);

    private SharedPreferences prefs;
    private EditText hostField;
    private Button findButton;
    private TextView titleView, artistView, qualityView, statusView, volumeView;
    private Button playButton;
    private CheckBox vibraBox, suonoBox;
    private ToneGenerator tone;
    private final Handler handler = new Handler(Looper.getMainLooper());
    private boolean visible, searching;

    // ---------------- Interfaccia ----------------

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        prefs = getSharedPreferences("impostazioni", MODE_PRIVATE);
        try { tone = new ToneGenerator(AudioManager.STREAM_MUSIC, 60); } catch (Exception e) { tone = null; }
        getWindow().setStatusBarColor(BG);
        getWindow().setNavigationBarColor(BG);

        int pad = dp(20);
        LinearLayout root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        root.setGravity(Gravity.CENTER_HORIZONTAL);
        root.setPadding(pad, pad, pad, pad);
        root.setBackgroundColor(BG);

        // Indirizzo di Volumio + "Cerca"
        LinearLayout top = new LinearLayout(this);
        top.setOrientation(LinearLayout.HORIZONTAL);
        top.setGravity(Gravity.CENTER_VERTICAL);
        hostField = new EditText(this);
        hostField.setSingleLine(true);
        hostField.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_URI);
        hostField.setImeOptions(EditorInfo.IME_ACTION_DONE);
        hostField.setHint("Indirizzo di Volumio");
        hostField.setHintTextColor(Color.rgb(110, 110, 115));
        hostField.setTextColor(Color.WHITE);
        hostField.setText(prefs.getString("host", ""));
        hostField.setOnEditorActionListener((v, id, ev) -> { saveHost(); hideKeyboard(); refresh(); return true; });
        top.addView(hostField, new LinearLayout.LayoutParams(0, -2, 1));
        findButton = smallButton("Cerca");
        top.addView(findButton, new LinearLayout.LayoutParams(-2, -2));
        findButton.setOnClickListener(v -> { feedback(v); hideKeyboard(); discover(); });
        root.addView(top, new LinearLayout.LayoutParams(-1, -2));

        LinearLayout.LayoutParams spacer = new LinearLayout.LayoutParams(-1, dp(28));
        root.addView(new View(this), spacer);

        titleView = label(root, 22, Typeface.DEFAULT_BOLD, Color.WHITE);
        artistView = label(root, 16, Typeface.DEFAULT, Color.rgb(200, 200, 205));
        qualityView = label(root, 13, Typeface.MONOSPACE, ACCENT);
        statusView = label(root, 13, Typeface.DEFAULT, Color.rgb(150, 150, 155));
        titleView.setText("Telecomando Volumio");
        artistView.setText(prefs.getString("host", "").isEmpty() ? "Premi \"Cerca\" per trovare Volumio" : "");

        LinearLayout row = buttonRow(root, 36);
        bigButton(row, "⏮", "prev");
        playButton = bigButton(row, "⏯", "toggle");
        bigButton(row, "⏭", "next");

        LinearLayout row2 = buttonRow(root, 16);
        bigButton(row2, "🔉", "volume&volume=minus");
        bigButton(row2, "⏹", "stop");
        bigButton(row2, "🔊", "volume&volume=plus");

        volumeView = label(root, 13, Typeface.DEFAULT, Color.rgb(150, 150, 155));

        vibraBox = check(root, "Vibrazione ai tocchi", prefs.getBoolean("vibra", true), "vibra", 28);
        suonoBox = check(root, "Suono ai tocchi", prefs.getBoolean("suono", false), "suono", 4);

        ScrollView scroll = new ScrollView(this);
        scroll.setFillViewport(true);
        scroll.setBackgroundColor(BG);
        scroll.addView(root);
        setContentView(scroll);

        if (prefs.getString("host", "").isEmpty()) discover();
    }

    @Override
    protected void onResume() {
        super.onResume();
        visible = true;
        refresh();
    }

    @Override
    protected void onPause() {
        super.onPause();
        visible = false;
        handler.removeCallbacksAndMessages(null);
    }

    @Override
    protected void onDestroy() {
        super.onDestroy();
        if (tone != null) tone.release();
    }

    private TextView label(LinearLayout parent, int size, Typeface tf, int color) {
        TextView t = new TextView(this);
        t.setTextSize(size);
        t.setTypeface(tf);
        t.setTextColor(color);
        t.setGravity(Gravity.CENTER);
        t.setPadding(0, dp(4), 0, 0);
        parent.addView(t, new LinearLayout.LayoutParams(-1, -2));
        return t;
    }

    private LinearLayout buttonRow(LinearLayout root, int topMargin) {
        LinearLayout row = new LinearLayout(this);
        row.setOrientation(LinearLayout.HORIZONTAL);
        row.setGravity(Gravity.CENTER);
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(-1, -2);
        lp.topMargin = dp(topMargin);
        root.addView(row, lp);
        return row;
    }

    private Button smallButton(String text) {
        Button b = new Button(this);
        b.setText(text);
        b.setTextColor(Color.WHITE);
        b.setAllCaps(false);
        GradientDrawable bg = new GradientDrawable();
        bg.setCornerRadius(dp(20));
        bg.setColor(CARD);
        b.setBackground(bg);
        b.setPadding(dp(18), 0, dp(18), 0);
        return b;
    }

    private Button bigButton(LinearLayout row, String text, String cmd) {
        Button b = new Button(this);
        b.setText(text);
        b.setTextSize(30);
        b.setTextColor(Color.WHITE);
        b.setAllCaps(false);
        GradientDrawable bg = new GradientDrawable();
        bg.setShape(GradientDrawable.OVAL);
        bg.setColor(CARD);
        b.setBackground(bg);
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(dp(88), dp(88));
        lp.leftMargin = dp(10);
        lp.rightMargin = dp(10);
        row.addView(b, lp);
        b.setOnClickListener(v -> {
            feedback(v);
            send(cmd);
        });
        return b;
    }

    private CheckBox check(LinearLayout parent, String text, boolean value, String key, int topMargin) {
        CheckBox c = new CheckBox(this);
        c.setText(text);
        c.setTextColor(Color.rgb(220, 220, 225));
        c.setChecked(value);
        c.setOnCheckedChangeListener((v, on) -> prefs.edit().putBoolean(key, on).apply());
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(-2, -2);
        lp.topMargin = dp(topMargin);
        parent.addView(c, lp);
        return c;
    }

    private int dp(int v) {
        return Math.round(v * getResources().getDisplayMetrics().density);
    }

    private void hideKeyboard() {
        InputMethodManager imm = (InputMethodManager) getSystemService(Context.INPUT_METHOD_SERVICE);
        if (imm != null) imm.hideSoftInputFromWindow(hostField.getWindowToken(), 0);
        hostField.clearFocus();
    }

    private String host() {
        return hostField.getText().toString().trim();
    }

    private void saveHost() {
        prefs.edit().putString("host", host()).apply();
    }

    /** Vibrazione breve e, se scelto, un bip a ogni tocco. */
    private void feedback(View v) {
        if (vibraBox != null && vibraBox.isChecked()) {
            boolean done = false;
            try {
                Vibrator vib = (Vibrator) getSystemService(Context.VIBRATOR_SERVICE);
                if (vib != null && vib.hasVibrator()) {
                    if (Build.VERSION.SDK_INT >= 26) vib.vibrate(VibrationEffect.createOneShot(40, VibrationEffect.DEFAULT_AMPLITUDE));
                    else vib.vibrate(40);
                    done = true;
                }
            } catch (Exception ignored) { }
            if (!done) v.performHapticFeedback(HapticFeedbackConstants.VIRTUAL_KEY,
                    HapticFeedbackConstants.FLAG_IGNORE_GLOBAL_SETTING);
        }
        if (suonoBox != null && suonoBox.isChecked() && tone != null) {
            try { tone.startTone(ToneGenerator.TONE_PROP_BEEP, 60); } catch (Exception ignored) { }
        }
    }

    // ---------------- Ricerca di Volumio sulla rete ----------------

    private void discover() {
        if (searching) return;
        searching = true;
        findButton.setEnabled(false);
        statusView.setText("Cerco Volumio sulla rete Wi-Fi...");
        new Thread(() -> {
            String found = null;
            if (isVolumio("volumio.local")) found = "volumio.local";
            String me = localIp();
            if (found == null && me != null) {
                String prefix = me.substring(0, me.lastIndexOf('.') + 1);
                ExecutorService pool = Executors.newFixedThreadPool(48);
                ExecutorCompletionService<String> ecs = new ExecutorCompletionService<>(pool);
                for (int i = 1; i <= 254; i++) {
                    final String ip = prefix + i;
                    ecs.submit(() -> isVolumio(ip) ? ip : null);
                }
                try {
                    for (int i = 0; i < 254 && found == null; i++) found = ecs.take().get();
                } catch (Exception ignored) {
                } finally {
                    pool.shutdownNow();
                }
            }
            final String ip = found;
            runOnUiThread(() -> {
                searching = false;
                findButton.setEnabled(true);
                if (ip == null) {
                    statusView.setText("Volumio non trovato: scrivi l'indirizzo a mano");
                } else {
                    hostField.setText(ip);
                    saveHost();
                    statusView.setText("Trovato Volumio: " + ip);
                    refresh();
                }
            });
        }).start();
    }

    private static boolean isVolumio(String ip) {
        String r = get("http://" + ip + "/api/v1/getState", 700, 1500);
        return r != null && r.contains("\"status\"");
    }

    private static String localIp() {
        try {
            String fallback = null;
            for (NetworkInterface ni : Collections.list(NetworkInterface.getNetworkInterfaces())) {
                if (!ni.isUp() || ni.isLoopback()) continue;
                for (InetAddress a : Collections.list(ni.getInetAddresses())) {
                    if (a instanceof Inet4Address && a.isSiteLocalAddress()) {
                        if (ni.getName().startsWith("wlan")) return a.getHostAddress();
                        if (fallback == null) fallback = a.getHostAddress();
                    }
                }
            }
            return fallback;
        } catch (Exception e) {
            return null;
        }
    }

    // ---------------- Comandi a Volumio ----------------

    private void send(String cmd) {
        String host = host();
        if (host.isEmpty()) {
            statusView.setText("Prima premi \"Cerca\" o scrivi l'indirizzo di Volumio");
            return;
        }
        saveHost();
        new Thread(() -> {
            String r = get("http://" + host + "/api/v1/commands/?cmd=" + cmd, 2500, 4000);
            if (r == null) runOnUiThread(() -> statusView.setText("Volumio non risponde"));
            handler.postDelayed(this::refresh, 600);
        }).start();
    }

    /** Legge cosa sta suonando e lo mostra; si ripete ogni 3 secondi. */
    private void refresh() {
        handler.removeCallbacksAndMessages(null);
        String host = host();
        if (!visible || host.isEmpty() || searching) return;
        new Thread(() -> {
            String r = get("http://" + host + "/api/v1/getState", 2500, 4000);
            runOnUiThread(() -> {
                if (r == null) {
                    statusView.setText("Volumio non risponde (" + host + ")");
                } else {
                    try {
                        JSONObject j = new JSONObject(r);
                        String status = j.optString("status", "");
                        String title = j.optString("title", "");
                        titleView.setText(title.isEmpty() || "null".equals(title) ? "Nessun brano" : title);
                        artistView.setText(join(" · ", j.optString("artist", ""), j.optString("album", "")));
                        qualityView.setText(join(" ", j.optString("trackType", ""),
                                j.optString("samplerate", ""), j.optString("bitdepth", "")));
                        statusView.setText("play".equals(status) ? "In riproduzione"
                                : "pause".equals(status) ? "In pausa" : "Fermo");
                        playButton.setText("play".equals(status) ? "⏸" : "▶");
                        int vol = j.optInt("volume", -1);
                        volumeView.setText(vol >= 0 ? "Volume " + vol + (j.optBoolean("mute") ? " (muto)" : "") : "");
                    } catch (Exception e) {
                        statusView.setText("Risposta di Volumio non valida");
                    }
                }
                if (visible) handler.postDelayed(this::refresh, 3000);
            });
        }).start();
    }

    private static String join(String sep, String... parts) {
        StringBuilder b = new StringBuilder();
        for (String p : parts) {
            if (p == null || p.isEmpty() || "null".equals(p)) continue;
            if (b.length() > 0) b.append(sep);
            b.append(p);
        }
        return b.toString();
    }

    private static String get(String url, int connectMs, int readMs) {
        HttpURLConnection c = null;
        try {
            c = (HttpURLConnection) new URL(url).openConnection();
            c.setConnectTimeout(connectMs);
            c.setReadTimeout(readMs);
            if (c.getResponseCode() != 200) return null;
            try (InputStream in = c.getInputStream()) {
                ByteArrayOutputStream b = new ByteArrayOutputStream();
                byte[] buf = new byte[4096];
                int n;
                while ((n = in.read(buf)) > 0) b.write(buf, 0, n);
                return b.toString("UTF-8");
            }
        } catch (Exception e) {
            return null;
        } finally {
            if (c != null) c.disconnect();
        }
    }
}
