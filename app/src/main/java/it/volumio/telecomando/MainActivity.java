package it.volumio.telecomando;

import android.app.Activity;
import android.app.AlertDialog;
import android.content.Context;
import android.content.SharedPreferences;
import android.graphics.Bitmap;
import android.graphics.BitmapFactory;
import android.graphics.Color;
import android.graphics.Outline;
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
import android.text.TextUtils;
import android.view.Gravity;
import android.view.HapticFeedbackConstants;
import android.view.View;
import android.view.ViewOutlineProvider;
import android.widget.Button;
import android.widget.CheckBox;
import android.widget.EditText;
import android.widget.FrameLayout;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.PopupMenu;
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

    private static final int ACCENT = Color.rgb(90, 225, 165);
    private static final int TEXT_DIM = Color.argb(180, 255, 255, 255);

    private SharedPreferences prefs;
    private TextView titleView, artistView, qualityView, statusView, volumeView;
    private View statusDot;
    private ImageView coverView, backdropView;
    private IconButton playButton;
    private ToneGenerator tone;
    private final Handler handler = new Handler(Looper.getMainLooper());
    private boolean visible, searching;
    private String lastArt = "";

    // Volume: tocco breve = qualche passo; tenendo premuto accelera piano.
    private static final int VOL_TAP = 2;          // passi per un tocco
    private static final int VOL_FIRST_DELAY = 350; // ms prima che parta la ripetizione
    private static final int VOL_REPEAT = 120;      // ms tra un passo e l'altro tenendo premuto
    private final Handler volHandler = new Handler(Looper.getMainLooper());
    private final ExecutorService volExec = Executors.newSingleThreadExecutor();
    private volatile int volTarget = -1;  // volume che vogliamo
    private volatile int volKnown = -1;   // ultimo volume letto da Volumio
    private long volTouchedAt;            // ultimo tocco sul volume
    private int volRepeats;
    private int volHeldDir;
    private long volHeldSince;
    private Runnable volRepeater;

    // ---------------- Interfaccia ----------------

    @Override
    protected void onCreate(Bundle savedInstanceState) {
        super.onCreate(savedInstanceState);
        prefs = getSharedPreferences("impostazioni", MODE_PRIVATE);
        try { tone = new ToneGenerator(AudioManager.STREAM_MUSIC, 60); } catch (Exception e) { tone = null; }
        getWindow().setStatusBarColor(Color.rgb(16, 18, 40));
        getWindow().setNavigationBarColor(Color.rgb(8, 8, 14));

        FrameLayout frame = new FrameLayout(this);
        // Sfondo: sfumatura notte (blu -> viola -> nero)
        GradientDrawable bg = new GradientDrawable(GradientDrawable.Orientation.TOP_BOTTOM,
                new int[]{Color.rgb(16, 18, 40), Color.rgb(38, 22, 62), Color.rgb(8, 8, 14)});
        frame.setBackground(bg);
        // ...con la copertina del brano, sfumata, dietro a tutto
        backdropView = new ImageView(this);
        backdropView.setScaleType(ImageView.ScaleType.CENTER_CROP);
        backdropView.setAlpha(0f);
        frame.addView(backdropView, new FrameLayout.LayoutParams(-1, -1));
        View veil = new View(this);
        veil.setBackground(new GradientDrawable(GradientDrawable.Orientation.TOP_BOTTOM,
                new int[]{Color.argb(150, 10, 10, 24), Color.argb(200, 20, 12, 36), Color.argb(245, 6, 6, 12)}));
        frame.addView(veil, new FrameLayout.LayoutParams(-1, -1));

        LinearLayout root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        root.setGravity(Gravity.CENTER_HORIZONTAL);
        root.setPadding(dp(20), dp(12), dp(20), dp(24));
        frame.addView(root, new FrameLayout.LayoutParams(-1, -1));

        // Barra in alto: nome + pallino di stato a sinistra, menu ⋮ a destra
        LinearLayout bar = new LinearLayout(this);
        bar.setOrientation(LinearLayout.HORIZONTAL);
        bar.setGravity(Gravity.CENTER_VERTICAL);
        statusDot = new View(this);
        dot(Color.GRAY);
        LinearLayout.LayoutParams dotLp = new LinearLayout.LayoutParams(dp(10), dp(10));
        dotLp.rightMargin = dp(10);
        bar.addView(statusDot, dotLp);
        TextView appName = new TextView(this);
        appName.setText("Volumio");
        appName.setTextColor(Color.WHITE);
        appName.setTextSize(20);
        appName.setTypeface(Typeface.create("sans-serif-medium", Typeface.NORMAL));
        appName.setLetterSpacing(0.04f);
        bar.addView(appName, new LinearLayout.LayoutParams(0, -2, 1));
        TextView menu = new TextView(this);
        menu.setText("⋮");
        menu.setTextSize(26);
        menu.setTextColor(Color.WHITE);
        menu.setGravity(Gravity.CENTER);
        menu.setOnClickListener(this::showMenu);
        bar.addView(menu, new LinearLayout.LayoutParams(dp(44), dp(44)));
        root.addView(bar, new LinearLayout.LayoutParams(-1, -2));

        // Copertina
        coverView = new ImageView(this);
        coverView.setScaleType(ImageView.ScaleType.CENTER_CROP);
        GradientDrawable coverBg = new GradientDrawable(GradientDrawable.Orientation.TL_BR,
                new int[]{Color.rgb(60, 50, 110), Color.rgb(30, 90, 120)});
        coverBg.setCornerRadius(dp(22));
        coverView.setBackground(coverBg);
        coverView.setOutlineProvider(new ViewOutlineProvider() {
            @Override public void getOutline(View v, Outline o) { o.setRoundRect(0, 0, v.getWidth(), v.getHeight(), dp(22)); }
        });
        coverView.setClipToOutline(true);
        coverView.setElevation(dp(16));
        // copertina più piccola sugli schermi bassi, così tutto sta nello schermo
        int screenDp = Math.round(getResources().getDisplayMetrics().heightPixels / getResources().getDisplayMetrics().density);
        int coverDp = Math.max(140, Math.min(200, (int) (screenDp * 0.25f)));
        LinearLayout.LayoutParams coverLp = new LinearLayout.LayoutParams(dp(coverDp), dp(coverDp));
        coverLp.topMargin = dp(10);
        root.addView(coverView, coverLp);

        titleView = label(root, 21, Typeface.create("sans-serif-medium", Typeface.NORMAL), Color.WHITE, 20);
        titleView.setMaxLines(2);
        titleView.setEllipsize(TextUtils.TruncateAt.END);
        artistView = label(root, 15, Typeface.DEFAULT, TEXT_DIM, 4);
        artistView.setSingleLine(true);
        artistView.setEllipsize(TextUtils.TruncateAt.END);
        qualityView = label(root, 12, Typeface.MONOSPACE, ACCENT, 6);
        statusView = label(root, 12, Typeface.DEFAULT, Color.argb(140, 255, 255, 255), 2);
        titleView.setText("Telecomando");

        // Tasti subito sotto la scritta della qualità
        LinearLayout row = buttonRow(root, 10);
        IconButton prev = iconButton(row, IconButton.Icon.PREV, false, 64, "prev");
        playButton = iconButton(row, IconButton.Icon.PLAY, true, 90, "toggle");
        IconButton next = iconButton(row, IconButton.Icon.NEXT, false, 64, "next");
        // indietro e avanti un po' più lontani dal play
        ((LinearLayout.LayoutParams) prev.getLayoutParams()).rightMargin = dp(30);
        ((LinearLayout.LayoutParams) next.getLayoutParams()).leftMargin = dp(30);

        LinearLayout row2 = buttonRow(root, 6);
        volumeButton(row2, IconButton.Icon.VOL_DOWN, -1);
        IconButton stop = iconButton(row2, IconButton.Icon.STOP, false, 50, "stop");
        volumeButton(row2, IconButton.Icon.VOL_UP, +1);

        volumeView = label(root, 12, Typeface.DEFAULT, Color.argb(160, 255, 255, 255), 6);

        // Monster Tube e Monster Radio: due tasti piccoli
        pill(root, "Monster Tube (YouTube, Internet Archive)", PillView.Kind.TUBE, 10,
                () -> startActivity(new android.content.Intent(this, BrowseActivity.class).putExtra("mode", "tube")));
        pill(root, "Monster Radio (Sintonizza radio FLAC)", PillView.Kind.RADIO, 8,
                () -> startActivity(new android.content.Intent(this, BrowseActivity.class).putExtra("mode", "radio")));

        root.addView(new View(this), new LinearLayout.LayoutParams(-1, 0, 1));

        setContentView(frame);

        if (host().isEmpty()) discover();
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

    private void dot(int color) {
        GradientDrawable d = new GradientDrawable();
        d.setShape(GradientDrawable.OVAL);
        d.setColor(color);
        statusDot.setBackground(d);
    }

    private TextView label(LinearLayout parent, int size, Typeface tf, int color, int topMargin) {
        TextView t = new TextView(this);
        t.setTextSize(size);
        t.setTypeface(tf);
        t.setTextColor(color);
        t.setGravity(Gravity.CENTER);
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(-1, -2);
        lp.topMargin = dp(topMargin);
        parent.addView(t, lp);
        return t;
    }

    private void pill(LinearLayout root, String text, PillView.Kind kind, int topMargin, Runnable onClick) {
        PillView p = new PillView(this, text, kind);
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(dp(250), dp(34));
        lp.topMargin = dp(topMargin);
        root.addView(p, lp);
        p.setOnClickListener(v -> { feedback(v); onClick.run(); });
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

    private IconButton iconButton(LinearLayout row, IconButton.Icon icon, boolean primary, int sizeDp, String cmd) {
        IconButton b = new IconButton(this, icon, primary);
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(dp(sizeDp), dp(sizeDp));
        lp.leftMargin = dp(12);
        lp.rightMargin = dp(12);
        row.addView(b, lp);
        b.setOnClickListener(v -> {
            feedback(v);
            send(cmd);
        });
        return b;
    }

    /** Tasto volume: tocco = +/-2, tenuto premuto = sale/scende con accelerazione dolce. */
    private void volumeButton(LinearLayout row, IconButton.Icon icon, int dir) {
        IconButton b = new IconButton(this, icon, false);
        LinearLayout.LayoutParams lp = new LinearLayout.LayoutParams(dp(50), dp(50));
        lp.leftMargin = dp(12);
        lp.rightMargin = dp(12);
        row.addView(b, lp);
        b.setOnTouchListener((v, e) -> {
            switch (e.getActionMasked()) {
                case android.view.MotionEvent.ACTION_DOWN:
                    v.getParent().requestDisallowInterceptTouchEvent(true);
                    b.pressLook(true);
                    feedback(v);
                    changeVolume(dir * VOL_TAP);
                    startVolumeRepeat(dir);
                    return true;
                case android.view.MotionEvent.ACTION_UP:
                case android.view.MotionEvent.ACTION_CANCEL:
                    stopVolumeRepeat();
                    b.pressLook(false);
                    if (e.getActionMasked() == android.view.MotionEvent.ACTION_UP) v.performClick();
                    return true;
                default:
                    return true; // il dito si muove un po': si continua a tenere premuto
            }
        });
    }

    /** Finché il dito resta giù, il volume continua a cambiare con accelerazione dolce. */
    private void startVolumeRepeat(int dir) {
        stopVolumeRepeat();
        volHeldDir = dir;
        volRepeats = 0;
        volHeldSince = android.os.SystemClock.uptimeMillis();
        volRepeater = new Runnable() {
            @Override public void run() {
                if (volHeldDir != dir) return;
                volRepeats++;
                long held = android.os.SystemClock.uptimeMillis() - volHeldSince;
                // Primi 2 secondi: 1 passo alla volta. Dopo 2 s: più veloce. Dopo 4 s: ancora un po' di più.
                int step = held < 2000 ? 1 : held < 4000 ? 2 : 3;
                changeVolume(dir * step);
                volHandler.postDelayed(this, held < 2000 ? VOL_REPEAT : 85);
            }
        };
        volHandler.postDelayed(volRepeater, VOL_FIRST_DELAY);
    }

    private void stopVolumeRepeat() {
        volHeldDir = 0;
        if (volRepeater != null) volHandler.removeCallbacks(volRepeater);
        volRepeater = null;
    }

    private void changeVolume(int delta) {
        if (host().isEmpty()) {
            statusView.setText("Prima trova Volumio: ⋮ > Cerca Volumio");
            return;
        }
        volTouchedAt = System.currentTimeMillis();
        int base = volTarget >= 0 ? volTarget : volKnown;
        if (base < 0) { // volume ancora sconosciuto: usa il comando semplice
            send(delta > 0 ? "volume&volume=plus" : "volume&volume=minus");
            return;
        }
        int nv = Math.max(0, Math.min(100, base + delta));
        if (nv == volTarget) return;
        volTarget = nv;
        volumeView.setText("Volume " + nv);
        volExec.execute(this::flushVolume);
    }

    /** Manda a Volumio solo l'ultimo valore voluto, senza accodare richieste. */
    private void flushVolume() {
        int v = volTarget;
        if (v < 0 || v == volKnown) return;
        String host = host();
        String r = get("http://" + host + "/api/v1/commands/?cmd=volume&volume=" + v, 2500, 4000);
        if (r != null) volKnown = v;
        else runOnUiThread(() -> { statusView.setText("Volumio non risponde"); dot(Color.rgb(230, 80, 80)); });
        handler.postDelayed(this::refresh, 800);
    }

    private int dp(int v) {
        return Math.round(v * getResources().getDisplayMetrics().density);
    }

    // ---------------- Menu e impostazioni ----------------

    private void showMenu(View anchor) {
        feedback(anchor);
        PopupMenu m = new PopupMenu(this, anchor);
        m.getMenu().add(0, 1, 0, "Impostazioni");
        m.getMenu().add(0, 2, 1, "Cerca Volumio");
        m.getMenu().add(0, 3, 2, "Info");
        m.setOnMenuItemClickListener(item -> {
            if (item.getItemId() == 1) showSettings();
            else if (item.getItemId() == 3) showInfo();
            else discover();
            return true;
        });
        m.show();
    }

    /** Finestra Info con la versione dell'app. */
    private void showInfo() {
        String ver = "?";
        try { ver = getPackageManager().getPackageInfo(getPackageName(), 0).versionName; } catch (Exception ignored) { }
        new AlertDialog.Builder(this)
                .setTitle("Telecomando Volumio")
                .setMessage("Versione " + ver + "\n\nAutore: ManuCW (GitHub)\ngithub.com/ManuCW/Volumio-Telecomando")
                .setPositiveButton("OK", null)
                .show();
    }

    private void showSettings() {
        LinearLayout box = new LinearLayout(this);
        box.setOrientation(LinearLayout.VERTICAL);
        box.setPadding(dp(22), dp(8), dp(22), 0);

        TextView l = new TextView(this);
        l.setText("Indirizzo IP del server Volumio");
        box.addView(l);
        EditText ip = new EditText(this);
        ip.setSingleLine(true);
        ip.setInputType(InputType.TYPE_CLASS_TEXT | InputType.TYPE_TEXT_VARIATION_URI);
        ip.setHint("es. 192.168.0.141");
        ip.setText(host());
        box.addView(ip);

        Button auto = new Button(this);
        auto.setText("Cerca automaticamente");
        auto.setAllCaps(false);
        box.addView(auto);

        CheckBox vibra = new CheckBox(this);
        vibra.setText("Vibrazione ai tocchi");
        vibra.setChecked(prefs.getBoolean("vibra", true));
        box.addView(vibra);
        CheckBox suono = new CheckBox(this);
        suono.setText("Suono ai tocchi");
        suono.setChecked(prefs.getBoolean("suono", false));
        box.addView(suono);

        AlertDialog d = new AlertDialog.Builder(this)
                .setTitle("Impostazioni")
                .setView(box)
                .setPositiveButton("Salva", (dlg, w) -> {
                    prefs.edit()
                            .putString("host", ip.getText().toString().trim())
                            .putBoolean("vibra", vibra.isChecked())
                            .putBoolean("suono", suono.isChecked())
                            .apply();
                    lastArt = "";
                    refresh();
                })
                .setNegativeButton("Annulla", null)
                .create();
        auto.setOnClickListener(v -> { d.dismiss(); discover(); });
        d.show();
    }

    private String host() {
        return prefs.getString("host", "").trim();
    }

    /** L'indirizzo di Volumio, letto anche dalle schermate Monster Tube e Monster Radio. */
    static String host(Context c) {
        return c.getSharedPreferences("impostazioni", MODE_PRIVATE).getString("host", "").trim();
    }

    /** Vibrazione breve e, se scelto, un bip a ogni tocco. */
    private void feedback(View v) {
        if (prefs.getBoolean("vibra", true)) {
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
        if (prefs.getBoolean("suono", false) && tone != null) {
            try { tone.startTone(ToneGenerator.TONE_PROP_BEEP, 60); } catch (Exception ignored) { }
        }
    }

    // ---------------- Ricerca di Volumio sulla rete ----------------

    private void discover() {
        if (searching) return;
        searching = true;
        statusView.setText("Cerco Volumio sulla rete Wi-Fi...");
        dot(Color.rgb(240, 190, 60));
        new Thread(() -> {
            String found = null;
            String me = localIp();
            if (me != null) {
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
            if (found == null && isVolumio("volumio.local")) found = "volumio.local";
            final String ip = found;
            runOnUiThread(() -> {
                searching = false;
                if (ip == null) {
                    statusView.setText("Volumio non trovato: inserisci l'IP in ⋮ > Impostazioni");
                    dot(Color.rgb(230, 80, 80));
                } else {
                    prefs.edit().putString("host", ip).apply();
                    statusView.setText("Volumio trovato");
                    lastArt = "";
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
            statusView.setText("Prima trova Volumio: ⋮ > Cerca Volumio");
            return;
        }
        new Thread(() -> {
            String r = get("http://" + host + "/api/v1/commands/?cmd=" + cmd, 2500, 4000);
            if (r == null) runOnUiThread(() -> { statusView.setText("Volumio non risponde"); dot(Color.rgb(230, 80, 80)); });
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
                    statusView.setText("Volumio non risponde");
                    dot(Color.rgb(230, 80, 80));
                } else {
                    try {
                        JSONObject j = new JSONObject(r);
                        String status = j.optString("status", "");
                        String title = clean(j.optString("title", ""));
                        titleView.setText(title.isEmpty() ? "Nessun brano" : title);
                        artistView.setText(join(" · ", clean(j.optString("artist", "")), clean(j.optString("album", ""))));
                        qualityView.setText(join("  ", clean(j.optString("trackType", "")).toUpperCase(),
                                clean(j.optString("samplerate", "")), clean(j.optString("bitdepth", ""))));
                        statusView.setText("play".equals(status) ? "In riproduzione"
                                : "pause".equals(status) ? "In pausa" : "Fermo");
                        dot("play".equals(status) ? ACCENT : Color.rgb(160, 160, 170));
                        playButton.setIcon("play".equals(status) ? IconButton.Icon.PAUSE : IconButton.Icon.PLAY);
                        int vol = j.optInt("volume", -1);
                        if (System.currentTimeMillis() - volTouchedAt < 1500) vol = volTarget;
                        else { volKnown = vol; volTarget = -1; }
                        volumeView.setText(vol >= 0 ? "Volume " + vol + (j.optBoolean("mute") ? " · muto" : "") : "");
                        loadArt(host, clean(j.optString("albumart", "")));
                    } catch (Exception e) {
                        statusView.setText("Risposta di Volumio non valida");
                    }
                }
                if (visible) handler.postDelayed(this::refresh, 3000);
            });
        }).start();
    }

    /** Scarica la copertina solo quando cambia. */
    private void loadArt(String host, String art) {
        if (art.equals(lastArt)) return;
        lastArt = art;
        if (art.isEmpty()) { coverView.setImageDrawable(null); backdropView.animate().alpha(0f).start(); return; }
        final String url = art.startsWith("http") ? art : "http://" + host + (art.startsWith("/") ? "" : "/") + art;
        new Thread(() -> {
            Bitmap b = null;
            try {
                HttpURLConnection c = (HttpURLConnection) new URL(url).openConnection();
                c.setConnectTimeout(3000);
                c.setReadTimeout(6000);
                try (InputStream in = c.getInputStream()) { b = BitmapFactory.decodeStream(in); }
                c.disconnect();
            } catch (Exception ignored) { }
            final Bitmap bmp = b;
            runOnUiThread(() -> {
                if (!art.equals(lastArt)) return;
                coverView.setImageBitmap(bmp);
                backdropView.setImageBitmap(bmp);
                backdropView.animate().alpha(bmp != null ? 0.55f : 0f).setDuration(600).start();
            });
        }).start();
    }

    private static String clean(String s) {
        return s == null || "null".equals(s) ? "" : s.trim();
    }

    private static String join(String sep, String... parts) {
        StringBuilder b = new StringBuilder();
        for (String p : parts) {
            if (p == null || p.isEmpty()) continue;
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
