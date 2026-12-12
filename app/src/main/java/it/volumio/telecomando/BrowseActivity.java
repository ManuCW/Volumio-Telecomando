package it.volumio.telecomando;

import android.app.Activity;
import android.content.ActivityNotFoundException;
import android.content.Intent;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.Paint;
import android.graphics.Path;
import android.graphics.RectF;
import android.graphics.Typeface;
import android.graphics.drawable.GradientDrawable;
import android.os.Bundle;
import android.os.Handler;
import android.os.Looper;
import android.speech.RecognizerIntent;
import android.text.Editable;
import android.text.TextUtils;
import android.text.TextWatcher;
import android.view.Gravity;
import android.view.KeyEvent;
import android.view.View;
import android.view.ViewGroup;
import android.view.inputmethod.EditorInfo;
import android.widget.BaseAdapter;
import android.widget.EditText;
import android.widget.HorizontalScrollView;
import android.widget.ImageView;
import android.widget.LinearLayout;
import android.widget.ListView;
import android.widget.TextView;

import org.json.JSONArray;
import org.json.JSONObject;

import java.io.ByteArrayOutputStream;
import java.io.InputStream;
import java.io.OutputStream;
import java.net.HttpURLConnection;
import java.net.URL;
import java.net.URLEncoder;
import java.util.ArrayDeque;
import java.util.ArrayList;
import java.util.List;
import java.util.Locale;

/**
 * Schermate Monster Tube e Monster Radio del telecomando: cercano e sfogliano
 * i plugin installati su Volumio e fanno suonare i brani o le radio su Volumio.
 * Il telefono fa solo da telecomando: la musica passa sempre da Volumio.
 */
public class BrowseActivity extends Activity {

    static final int BG = Color.rgb(24, 20, 34), CARD = Color.rgb(40, 36, 56), FIELD = Color.rgb(52, 47, 74);
    static final int DIM = Color.rgb(170, 160, 200), ORANGE = Color.rgb(255, 130, 40), GREEN = Color.rgb(30, 160, 90);
    static final String RADIO_ROOT = "music_service/monster_radio";
    static final int VOICE = 7;

    boolean radio;
    String host;
    final Handler ui = new Handler(Looper.getMainLooper());
    final ArrayDeque<String> history = new ArrayDeque<>();
    final List<JSONObject> all = new ArrayList<>();   // elementi della pagina
    final List<JSONObject> shown = new ArrayList<>(); // dopo il filtro
    String filterSource = "all";                      // tube: all, yt, ia
    String pageTitle = "";

    EditText box;
    LinearLayout chips;
    TextView info, barTitle, barSub;
    View header, bar;
    ListView list;
    RowAdapter adapter;

    int dp(float v) { return Math.round(v * getResources().getDisplayMetrics().density); }

    GradientDrawable round(int color, float r) {
        GradientDrawable g = new GradientDrawable();
        g.setColor(color);
        g.setCornerRadius(dp(r));
        return g;
    }

    TextView text(String s, float sp, int color, boolean bold) {
        TextView t = new TextView(this);
        t.setText(s);
        t.setTextSize(sp);
        t.setTextColor(color);
        if (bold) t.setTypeface(Typeface.DEFAULT_BOLD);
        return t;
    }

    @Override
    protected void onCreate(Bundle b) {
        super.onCreate(b);
        radio = "radio".equals(getIntent().getStringExtra("mode"));
        host = MainActivity.host(this);
        getWindow().setStatusBarColor(BG);
        getWindow().setNavigationBarColor(BG);

        LinearLayout root = new LinearLayout(this);
        root.setOrientation(LinearLayout.VERTICAL);
        root.setBackgroundColor(BG);
        root.setPadding(dp(12), dp(12), dp(12), dp(10));

        // titolo con l'icona del plugin
        LinearLayout head = new LinearLayout(this);
        head.setGravity(Gravity.CENTER_VERTICAL);
        ImageView icon = new ImageView(this);
        icon.setImageResource(radio ? R.drawable.ic_monster_radio : R.drawable.ic_monster_tube);
        head.addView(icon, new LinearLayout.LayoutParams(dp(28), dp(28)));
        TextView title = text(radio ? "Monster Radio" : "Monster Tube", 19, Color.WHITE, true);
        title.setPadding(dp(10), 0, 0, 0);
        head.addView(title);
        root.addView(head);

        // barra: indietro, (inizio), ricerca arrotondata, microfono
        LinearLayout tb = new LinearLayout(this);
        tb.setGravity(Gravity.CENTER_VERTICAL);
        LinearLayout.LayoutParams tbl = new LinearLayout.LayoutParams(-1, dp(42));
        tbl.topMargin = dp(12);
        root.addView(tb, tbl);
        tb.addView(new Glyph(this, 0, () -> goBack()), new LinearLayout.LayoutParams(dp(42), dp(42)));
        if (radio) addSpaced(tb, new Glyph(this, 1, () -> { history.clear(); load(RADIO_ROOT); }));
        box = new EditText(this);
        box.setSingleLine(true);
        box.setTextColor(Color.WHITE);
        box.setHintTextColor(Color.rgb(140, 130, 170));
        box.setHint(radio ? "Filtra: jazz, paradise..." : "Cerca su YouTube e Internet Archive");
        box.setTextSize(15);
        box.setBackground(round(FIELD, 21));
        box.setPadding(dp(16), 0, dp(12), 0);
        box.setImeOptions(EditorInfo.IME_ACTION_SEARCH);
        LinearLayout.LayoutParams bl = new LinearLayout.LayoutParams(0, dp(42), 1f);
        bl.leftMargin = dp(8);
        tb.addView(box, bl);
        addSpaced(tb, new Glyph(this, 2, this::voice));
        if (radio) {
            box.addTextChangedListener(new TextWatcher() {
                public void beforeTextChanged(CharSequence s, int a, int c, int d) {}
                public void onTextChanged(CharSequence s, int a, int c, int d) {}
                public void afterTextChanged(Editable s) { fill(); }
            });
        } else {
            box.setOnEditorActionListener((v, id, e) -> {
                if (id == EditorInfo.IME_ACTION_SEARCH || (e != null && e.getKeyCode() == KeyEvent.KEYCODE_ENTER)) { search(); return true; }
                return false;
            });
        }

        // Monster Tube: pillole Tutto / YouTube / Internet Archive
        if (!radio) {
            HorizontalScrollView hs = new HorizontalScrollView(this);
            hs.setHorizontalScrollBarEnabled(false);
            chips = new LinearLayout(this);
            hs.addView(chips);
            LinearLayout.LayoutParams hl = new LinearLayout.LayoutParams(-1, -2);
            hl.topMargin = dp(10);
            root.addView(hs, hl);
            chip("Tutto", "all");
            chip("YouTube", "yt");
            chip("Internet Archive", "ia");
            paintChips();
        }

        info = text("", 12, DIM, false);
        info.setPadding(dp(4), dp(8), 0, dp(4));
        root.addView(info);

        // Monster Radio: intestazione bianca arrotondata
        if (radio) {
            LinearLayout h = new LinearLayout(this);
            h.setGravity(Gravity.CENTER_VERTICAL);
            h.setBackground(round(Color.rgb(245, 245, 248), 14));
            h.setPadding(dp(14), 0, dp(14), 0);
            TextView a = text("Radio", 13, Color.rgb(40, 36, 56), true);
            h.addView(a, new LinearLayout.LayoutParams(0, -2, 1.2f));
            TextView q = text("Qualità e genere", 13, Color.rgb(40, 36, 56), true);
            h.addView(q, new LinearLayout.LayoutParams(0, -2, 1f));
            header = h;
            LinearLayout.LayoutParams hp = new LinearLayout.LayoutParams(-1, dp(30));
            hp.bottomMargin = dp(6);
            root.addView(header, hp);
        }

        list = new ListView(this);
        list.setDivider(null);
        list.setDividerHeight(radio ? 0 : dp(8));
        list.setSelector(android.R.color.transparent);
        adapter = new RowAdapter();
        list.setAdapter(adapter);
        list.setOnItemClickListener((p, v, pos, id) -> open(shown.get(pos)));
        // tenendo premuto su un album o un brano: riproduci ora, aggiungi alla coda, apri
        list.setOnItemLongClickListener((p, v, pos, id) -> {
            JSONObject o = shown.get(pos);
            if (radio && "folder".equals(o.optString("type"))) return false;
            actions(o);
            return true;
        });
        root.addView(list, new LinearLayout.LayoutParams(-1, 0, 1f));

        // barra in basso: cosa suona su Volumio
        LinearLayout pb = new LinearLayout(this);
        pb.setOrientation(LinearLayout.VERTICAL);
        pb.setPadding(dp(16), dp(10), dp(16), dp(10));
        GradientDrawable g = new GradientDrawable(GradientDrawable.Orientation.LEFT_RIGHT,
                radio ? new int[]{Color.rgb(205, 90, 20), Color.rgb(255, 150, 40)} : new int[]{Color.rgb(30, 160, 90), Color.rgb(90, 210, 130)});
        g.setCornerRadius(dp(20));
        pb.setBackground(g);
        barTitle = text("", 15, Color.WHITE, true);
        barTitle.setSingleLine(true);
        barTitle.setEllipsize(TextUtils.TruncateAt.END);
        barSub = text("", 12, radio ? Color.rgb(255, 235, 215) : Color.rgb(225, 250, 235), false);
        barSub.setSingleLine(true);
        barSub.setEllipsize(TextUtils.TruncateAt.END);
        pb.addView(barTitle);
        pb.addView(barSub);
        pb.setOnClickListener(v -> command("toggle"));
        bar = pb;
        bar.setVisibility(View.GONE);
        LinearLayout.LayoutParams pl = new LinearLayout.LayoutParams(-1, -2);
        pl.topMargin = dp(8);
        root.addView(bar, pl);

        setContentView(root);

        if (host.isEmpty()) info.setText("Prima trova Volumio dal telecomando: ⋮ > Cerca Volumio");
        else if (radio) load(RADIO_ROOT);
        else info.setText("Scrivi cosa cercare, oppure tocca il microfono");
    }

    @Override
    protected void onResume() { super.onResume(); poll(); }

    @Override
    protected void onPause() { super.onPause(); ui.removeCallbacksAndMessages(null); }

    @Override
    public void onBackPressed() { goBack(); }

    void addSpaced(LinearLayout row, View v) {
        LinearLayout.LayoutParams l = new LinearLayout.LayoutParams(dp(42), dp(42));
        l.leftMargin = dp(8);
        row.addView(v, l);
    }

    void chip(String label, String key) {
        TextView c = text(label, 13, Color.WHITE, false);
        c.setPadding(dp(14), dp(6), dp(14), dp(6));
        c.setTag(key);
        c.setOnClickListener(v -> { filterSource = key; paintChips(); fill(); });
        LinearLayout.LayoutParams p = new LinearLayout.LayoutParams(-2, -2);
        p.rightMargin = dp(8);
        chips.addView(c, p);
    }

    void paintChips() {
        for (int i = 0; i < chips.getChildCount(); i++) {
            View v = chips.getChildAt(i);
            v.setBackground(round(filterSource.equals(v.getTag()) ? GREEN : FIELD, 16));
        }
    }

    void goBack() {
        if (history.size() > 1) { history.pop(); load(history.pop()); return; }
        finish();
    }

    // ------------------------------------------------------------ voce

    void voice() {
        Intent i = new Intent(RecognizerIntent.ACTION_RECOGNIZE_SPEECH);
        i.putExtra(RecognizerIntent.EXTRA_LANGUAGE_MODEL, RecognizerIntent.LANGUAGE_MODEL_FREE_FORM);
        i.putExtra(RecognizerIntent.EXTRA_LANGUAGE, "it-IT");
        i.putExtra(RecognizerIntent.EXTRA_PROMPT, radio ? "Che radio cerchi?" : "Cosa vuoi ascoltare?");
        try { startActivityForResult(i, VOICE); }
        catch (ActivityNotFoundException e) { info.setText("Sul telefono manca il riconoscimento vocale di Google"); }
    }

    @Override
    protected void onActivityResult(int req, int res, Intent data) {
        super.onActivityResult(req, res, data);
        if (req != VOICE || res != RESULT_OK || data == null) return;
        ArrayList<String> r = data.getStringArrayListExtra(RecognizerIntent.EXTRA_RESULTS);
        if (r == null || r.isEmpty()) return;
        box.setText(r.get(0));
        box.setSelection(box.getText().length());
        if (!radio) search();
    }

    // ------------------------------------------------------------ dati

    void search() {
        String q = box.getText().toString().trim();
        if (q.isEmpty() || host.isEmpty()) return;
        info.setText("Cerco \"" + q + "\"...");
        all.clear();
        fill();
        history.clear();
        String url;
        try { url = "http://" + host + "/api/v1/search?query=" + URLEncoder.encode(q, "UTF-8"); } catch (Exception e) { return; }
        history.push("search:" + q);
        new Thread(() -> {
            String r = get(url, 3000, 20000);
            ui.post(() -> show(r, true));
        }).start();
    }

    void load(String uri) {
        if (host.isEmpty()) return;
        history.push(uri);
        info.setText("Carico...");
        if (radio) box.setText("");
        String url;
        try { url = "http://" + host + "/api/v1/browse?uri=" + URLEncoder.encode(uri, "UTF-8"); } catch (Exception e) { return; }
        new Thread(() -> {
            String r = get(url, 3000, 20000);
            ui.post(() -> show(r, false));
        }).start();
    }

    // Tiene solo i risultati dei plugin Monster (la ricerca di Volumio restituisce anche il resto)
    static boolean isMonsterList(JSONObject l) {
        String t = l.optString("title");
        if (t.startsWith("Monster Tube") || t.startsWith("Monster Radio")) return true;
        JSONArray it = l.optJSONArray("items");
        if (it == null || it.length() == 0) return false;
        String s = it.optJSONObject(0) == null ? "" : it.optJSONObject(0).optString("service");
        return s.equals("monster_tube") || s.equals("youtube_semplice") || s.equals("monster_radio");
    }

    void show(String r, boolean fromSearch) {
        all.clear();
        pageTitle = "";
        try {
            JSONArray lists = new JSONObject(r).getJSONObject("navigation").getJSONArray("lists");
            for (int i = 0; i < lists.length(); i++) {
                JSONObject l = lists.getJSONObject(i);
                if (fromSearch && !isMonsterList(l)) continue;
                if (!radio && !fromSearch && !isMonsterList(l) && lists.length() > 1) continue;
                if (pageTitle.isEmpty()) pageTitle = l.optString("title");
                boolean ia = l.optString("title").contains("Internet Archive");
                JSONArray it = l.optJSONArray("items");
                if (it == null) continue;
                for (int k = 0; k < it.length(); k++) {
                    JSONObject o = it.getJSONObject(k);
                    if (ia) o.put("_ia", true);
                    all.add(o);
                }
            }
            info.setText(all.isEmpty() ? (fromSearch ? "Nessun risultato da Monster Tube" : "Niente qui")
                    : (radio ? pageTitle + " · tocca per ascoltare su Volumio" : all.size() + " risultati · tocca per aprire o ascoltare"));
        } catch (Exception e) {
            info.setText(r == null ? "Volumio non risponde" : "Il plugin non ha risposto: è installato e acceso?");
        }
        fill();
    }

    static boolean isIa(JSONObject o) {
        String u = o.optString("uri");
        return o.optBoolean("_ia") || u.contains("/ia/") || u.contains("/iafile/") || u.contains("archive");
    }

    void fill() {
        shown.clear();
        String f = radio ? box.getText().toString().trim().toLowerCase(Locale.ROOT) : "";
        int n = 0;
        for (JSONObject o : all) {
            if (!radio) {
                if (filterSource.equals("ia") && !isIa(o)) continue;
                if (filterSource.equals("yt") && isIa(o)) continue;
            }
            if (!f.isEmpty() && (o.optString("title") + " " + o.optString("artist")).toLowerCase(Locale.ROOT).indexOf(f) < 0) continue;
            boolean folder = "folder".equals(o.optString("type"));
            try { o.put("_n", folder ? 0 : ++n); } catch (Exception ignored) { }
            shown.add(o);
        }
        boolean stations = false;
        for (JSONObject o : shown) if (!"folder".equals(o.optString("type"))) { stations = true; break; }
        if (header != null) header.setVisibility(stations ? View.VISIBLE : View.GONE);
        adapter.notifyDataSetChanged();
    }

    void open(JSONObject o) {
        if ("folder".equals(o.optString("type"))) { load(o.optString("uri")); return; }
        final String name = o.optString("title");
        info.setText("Avvio " + name + "...");
        JSONObject item = itemOf(o);
        // dentro un album: parte dal brano toccato e poi continua con tutti gli altri
        String body = "{\"item\":" + item + "}";
        boolean inAlbum = !radio && !history.isEmpty() && !history.peek().startsWith("search:");
        if (inAlbum) {
            JSONArray tracks = new JSONArray();
            int index = 0;
            for (JSONObject x : all) {
                if ("folder".equals(x.optString("type"))) continue;
                if (x == o) index = tracks.length();
                tracks.put(itemOf(x));
            }
            if (tracks.length() > 1) body = "{\"list\":" + tracks + ",\"index\":" + index + ",\"item\":" + item + "}";
        }
        final String payload = body;
        new Thread(() -> {
            String r = post("http://" + host + "/api/v1/replaceAndPlay", payload);
            ui.post(() -> {
                info.setText(r == null ? "Volumio non ha accettato il comando" : "In onda su Volumio: " + name);
                ui.postDelayed(this::poll, 1200);
            });
        }).start();
    }

    // pulizia: l'elemento come lo vuole Volumio, senza i campi interni che iniziano con _
    static JSONObject itemOf(JSONObject o) {
        JSONObject item = new JSONObject();
        try {
            for (java.util.Iterator<String> it = o.keys(); it.hasNext(); ) {
                String k = it.next();
                if (!k.startsWith("_")) item.put(k, o.get(k));
            }
        } catch (Exception ignored) { }
        return item;
    }

    void addToQueue(JSONObject o) {
        final String name = o.optString("title");
        info.setText("Aggiungo alla coda: " + name + "...");
        JSONObject item = itemOf(o);
        new Thread(() -> {
            String r = post("http://" + host + "/api/v1/addToQueue", item.toString());
            ui.post(() -> info.setText(r == null ? "Volumio non ha accettato il comando" : "Aggiunto alla coda: " + name));
        }).start();
    }

    // scheda che sale dal basso con le azioni
    void actions(JSONObject o) {
        boolean folder = "folder".equals(o.optString("type"));
        android.app.Dialog d = new android.app.Dialog(this);
        d.requestWindowFeature(android.view.Window.FEATURE_NO_TITLE);
        LinearLayout box = new LinearLayout(this);
        box.setOrientation(LinearLayout.VERTICAL);
        box.setPadding(dp(18), dp(14), dp(18), dp(18));
        GradientDrawable bg = new GradientDrawable();
        bg.setColor(Color.rgb(36, 32, 52));
        bg.setCornerRadii(new float[]{dp(22), dp(22), dp(22), dp(22), 0, 0, 0, 0});
        box.setBackground(bg);
        View grip = new View(this);
        grip.setBackground(round(Color.rgb(90, 84, 120), 2));
        LinearLayout.LayoutParams gl = new LinearLayout.LayoutParams(dp(40), dp(4));
        gl.gravity = Gravity.CENTER_HORIZONTAL;
        gl.bottomMargin = dp(12);
        box.addView(grip, gl);
        TextView t = text(o.optString("title"), 16, Color.WHITE, true);
        t.setSingleLine(true);
        t.setEllipsize(TextUtils.TruncateAt.END);
        box.addView(t);
        TextView s = text(join(" · ", folder ? "Album" : "Brano", clean(o.optString("artist"))), 12, DIM, false);
        s.setPadding(0, dp(2), 0, dp(10));
        box.addView(s);
        sheetRow(box, d, Color.rgb(100, 180, 255), "▶", "Riproduci ora",
                folder ? "Svuota la coda e fa partire l'album" : "Svuota la coda e fa partire il brano", () -> open2(o));
        sheetRow(box, d, GREEN, "+", "Aggiungi alla coda", "Lo mette in fondo, dopo quello che suona", () -> addToQueue(o));
        if (folder) sheetRow(box, d, Color.rgb(90, 84, 120), "↗", "Apri l'album", "Mostra i brani uno per uno", () -> load(o.optString("uri")));
        d.setContentView(box);
        android.view.Window w = d.getWindow();
        if (w != null) {
            w.setBackgroundDrawable(new android.graphics.drawable.ColorDrawable(Color.TRANSPARENT));
            w.setLayout(ViewGroup.LayoutParams.MATCH_PARENT, ViewGroup.LayoutParams.WRAP_CONTENT);
            w.setGravity(Gravity.BOTTOM);
        }
        d.show();
    }

    void sheetRow(LinearLayout box, android.app.Dialog d, int color, String sym, String title, String sub, Runnable run) {
        LinearLayout r = new LinearLayout(this);
        r.setGravity(Gravity.CENTER_VERTICAL);
        r.setPadding(0, dp(8), 0, dp(8));
        TextView c = text(sym, 11, Color.WHITE, true);
        c.setGravity(Gravity.CENTER);
        GradientDrawable g = new GradientDrawable();
        g.setShape(GradientDrawable.OVAL);
        g.setColor(color);
        c.setBackground(g);
        r.addView(c, new LinearLayout.LayoutParams(dp(24), dp(24)));
        LinearLayout tx = new LinearLayout(this);
        tx.setOrientation(LinearLayout.VERTICAL);
        tx.setPadding(dp(14), 0, 0, 0);
        tx.addView(text(title, 15, Color.WHITE, true));
        tx.addView(text(sub, 12, DIM, false));
        r.addView(tx, new LinearLayout.LayoutParams(0, -2, 1f));
        r.setOnClickListener(v -> { d.dismiss(); run.run(); });
        box.addView(r);
    }

    // riproduci subito anche una cartella (un album intero)
    void open2(JSONObject o) {
        final String name = o.optString("title");
        info.setText("Avvio " + name + "...");
        JSONObject item = itemOf(o);
        new Thread(() -> {
            String r = post("http://" + host + "/api/v1/replaceAndPlay", "{\"item\":" + item + "}");
            ui.post(() -> { info.setText(r == null ? "Volumio non ha accettato il comando" : "In onda su Volumio: " + name); ui.postDelayed(this::poll, 1200); });
        }).start();
    }

    void command(String cmd) {
        if (host.isEmpty()) return;
        new Thread(() -> { get("http://" + host + "/api/v1/commands/?cmd=" + cmd, 2500, 4000); ui.postDelayed(this::poll, 700); }).start();
    }

    // barra in basso: legge cosa suona ogni 3 secondi
    void poll() {
        ui.removeCallbacksAndMessages(null);
        if (host.isEmpty()) return;
        new Thread(() -> {
            String r = get("http://" + host + "/api/v1/getState", 2500, 4000);
            ui.post(() -> {
                try {
                    JSONObject j = new JSONObject(r);
                    String t = clean(j.optString("title"));
                    if (t.isEmpty()) bar.setVisibility(View.GONE);
                    else {
                        bar.setVisibility(View.VISIBLE);
                        barTitle.setText(t);
                        String st = j.optString("status");
                        String q = join("  ", clean(j.optString("trackType")).toUpperCase(Locale.ROOT), clean(j.optString("bitdepth")), clean(j.optString("samplerate")));
                        String a = clean(j.optString("artist"));
                        barSub.setText(join(" · ", "play".equals(st) ? "In onda su Volumio" : "pause".equals(st) ? "In pausa" : "Fermo", a, q));
                    }
                } catch (Exception ignored) { }
                ui.postDelayed(this::poll, 3000);
            });
        }).start();
    }

    static String clean(String s) { return s == null || "null".equals(s) ? "" : s.trim(); }

    static String join(String sep, String... parts) {
        StringBuilder b = new StringBuilder();
        for (String p : parts) { if (p == null || p.isEmpty()) continue; if (b.length() > 0) b.append(sep); b.append(p); }
        return b.toString();
    }

    static String get(String url, int connectMs, int readMs) {
        HttpURLConnection c = null;
        try {
            c = (HttpURLConnection) new URL(url).openConnection();
            c.setConnectTimeout(connectMs);
            c.setReadTimeout(readMs);
            if (c.getResponseCode() != 200) return null;
            return read(c.getInputStream());
        } catch (Exception e) { return null; } finally { if (c != null) c.disconnect(); }
    }

    static String post(String url, String json) {
        HttpURLConnection c = null;
        try {
            c = (HttpURLConnection) new URL(url).openConnection();
            c.setConnectTimeout(3000);
            c.setReadTimeout(15000);
            c.setRequestMethod("POST");
            c.setDoOutput(true);
            c.setRequestProperty("Content-Type", "application/json");
            try (OutputStream o = c.getOutputStream()) { o.write(json.getBytes("UTF-8")); }
            if (c.getResponseCode() / 100 != 2) return null;
            return read(c.getInputStream());
        } catch (Exception e) { return null; } finally { if (c != null) c.disconnect(); }
    }

    static String read(InputStream in) throws java.io.IOException {
        try (InputStream i = in) {
            ByteArrayOutputStream b = new ByteArrayOutputStream();
            byte[] buf = new byte[8192];
            int n;
            while ((n = i.read(buf)) > 0) b.write(buf, 0, n);
            return b.toString("UTF-8");
        }
    }

    // ------------------------------------------------------------ righe

    static int folderColor(String uri) {
        if (uri.endsWith("/recommended")) return Color.rgb(240, 100, 150);
        if (uri.endsWith("/top")) return Color.rgb(255, 150, 40);
        if (uri.endsWith("/hires")) return Color.rgb(80, 200, 255);
        if (uri.endsWith("/genres")) return Color.rgb(200, 120, 255);
        if (uri.endsWith("/countries")) return Color.rgb(90, 210, 140);
        return 0;
    }

    class RowAdapter extends BaseAdapter {
        public int getCount() { return shown.size(); }
        public Object getItem(int i) { return shown.get(i); }
        public long getItemId(int i) { return i; }

        public View getView(int i, View convert, ViewGroup parent) {
            JSONObject o = shown.get(i);
            boolean folder = "folder".equals(o.optString("type"));
            LinearLayout row = new LinearLayout(BrowseActivity.this);
            row.setGravity(Gravity.CENTER_VERTICAL);
            if (radio) {
                int rootColor = folderColor(o.optString("uri"));
                boolean rootPage = rootColor != 0;
                row.setPadding(dp(8), dp(rootPage ? 9 : 5), dp(8), dp(rootPage ? 9 : 5));
                RowIcon ic = new RowIcon(BrowseActivity.this, rootPage ? 3 : folder ? 4 : 5, rootPage ? rootColor : ORANGE, o.optInt("_n"), o.optString("uri"));
                row.addView(ic, new LinearLayout.LayoutParams(dp(rootPage ? 34 : 22), dp(rootPage ? 34 : 22)));
                TextView a = text(o.optString("title"), rootPage ? 15 : 13, folder && !rootPage ? Color.rgb(255, 170, 90) : Color.WHITE, true);
                a.setSingleLine(true);
                a.setEllipsize(TextUtils.TruncateAt.END);
                a.setPadding(dp(10), 0, dp(6), 0);
                row.addView(a, new LinearLayout.LayoutParams(0, -2, 1.2f));
                if (!folder) {
                    TextView q = text(o.optString("artist"), 11, DIM, false);
                    q.setSingleLine(true);
                    q.setEllipsize(TextUtils.TruncateAt.END);
                    row.addView(q, new LinearLayout.LayoutParams(0, -2, 1f));
                }
                return row;
            }
            row.setPadding(dp(10), dp(10), dp(10), dp(10));
            row.setBackground(round(CARD, 12));
            boolean ia = isIa(o);
            RowIcon ic = new RowIcon(BrowseActivity.this, folder ? 0 : 1, folder ? (ia ? Color.rgb(60, 140, 220) : Color.rgb(150, 90, 220)) : (ia ? Color.rgb(60, 140, 220) : GREEN), 0, "");
            row.addView(ic, new LinearLayout.LayoutParams(dp(20), dp(20)));
            LinearLayout tx = new LinearLayout(BrowseActivity.this);
            tx.setOrientation(LinearLayout.VERTICAL);
            tx.setPadding(dp(12), 0, 0, 0);
            TextView a = text(o.optString("title"), 14, Color.WHITE, true);
            a.setSingleLine(true);
            a.setEllipsize(TextUtils.TruncateAt.END);
            String sub = join(" · ", ia ? "Internet Archive" : "YouTube", clean(o.optString("artist")));
            TextView s = text(sub, 12, DIM, false);
            s.setSingleLine(true);
            s.setEllipsize(TextUtils.TruncateAt.END);
            tx.addView(a);
            tx.addView(s);
            row.addView(tx, new LinearLayout.LayoutParams(0, -2, 1f));
            return row;
        }
    }

    // iconette: 0 cartella, 1 nota, 3 cartella iniziale di Monster Radio, 4 genere/paese, 5 numero della radio
    static class RowIcon extends View {
        final int kind, color, number;
        final String uri;
        final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG);

        RowIcon(Activity a, int kind, int color, int number, String uri) {
            super(a); this.kind = kind; this.color = color; this.number = number; this.uri = uri;
        }

        @Override
        protected void onDraw(Canvas c) {
            float w = getWidth(), cx = w / 2f, cy = getHeight() / 2f, r = w / 2f, u = r / 3.3f;
            p.setStyle(Paint.Style.FILL);
            p.setColor(color);
            if (kind == 0 || kind == 1) c.drawRoundRect(new RectF(0, 0, w, getHeight()), w * 0.28f, w * 0.28f, p);
            else c.drawCircle(cx, cy, r, p);
            int ink = kind == 3 ? Color.rgb(30, 26, 40) : Color.WHITE;
            p.setColor(ink);
            p.setStrokeCap(Paint.Cap.ROUND);
            if (kind == 5) {
                p.setTypeface(Typeface.DEFAULT_BOLD);
                p.setTextSize(r * (number > 99 ? 0.8f : 1.0f));
                p.setTextAlign(Paint.Align.CENTER);
                Paint.FontMetrics fm = p.getFontMetrics();
                c.drawText(String.valueOf(number), cx, cy - (fm.ascent + fm.descent) / 2f, p);
            } else if (kind == 4) {
                Path t = new Path();
                t.moveTo(cx - u * 0.8f, cy - u * 1.3f);
                t.lineTo(cx + u * 1.3f, cy);
                t.lineTo(cx - u * 0.8f, cy + u * 1.3f);
                t.close();
                c.drawPath(t, p);
            } else if (kind == 0) {
                p.setStyle(Paint.Style.STROKE);
                p.setStrokeWidth(u * 0.4f);
                c.drawRoundRect(new RectF(cx - 1.9f * u, cy - 1.1f * u, cx + 1.9f * u, cy + 1.5f * u), u * 0.4f, u * 0.4f, p);
                c.drawLine(cx - 1.9f * u, cy - 1.6f * u, cx - 0.5f * u, cy - 1.6f * u, p);
            } else if (kind == 1) {
                c.drawOval(new RectF(cx - 1.5f * u, cy + 0.5f * u, cx - 0.1f * u, cy + 1.7f * u), p);
                p.setStyle(Paint.Style.STROKE);
                p.setStrokeWidth(u * 0.4f);
                c.drawLine(cx - 0.25f * u, cy + 1.1f * u, cx - 0.25f * u, cy - 1.9f * u, p);
                c.drawLine(cx - 0.25f * u, cy - 1.9f * u, cx + 1.5f * u, cy - 1.2f * u, p);
            } else if (kind == 3) {
                drawRootSymbol(c, cx, cy, r * 0.62f);
            }
        }

        void drawRootSymbol(Canvas c, float cx, float cy, float r) {
            p.setStyle(Paint.Style.FILL);
            if (uri.endsWith("/recommended")) {
                Path s = new Path();
                for (int i = 0; i < 10; i++) {
                    double a = Math.PI / 2 + i * Math.PI / 5;
                    float rr = i % 2 == 0 ? r : r * 0.45f;
                    float x = cx + rr * (float) Math.cos(a), y = cy - rr * (float) Math.sin(a);
                    if (i == 0) s.moveTo(x, y); else s.lineTo(x, y);
                }
                s.close();
                c.drawPath(s, p);
            } else if (uri.endsWith("/top")) {
                c.drawRect(cx - 0.8f * r, cy - 0.95f * r, cx + 0.8f * r, cy - 0.25f * r, p);
                c.drawArc(new RectF(cx - 0.8f * r, cy - 0.95f * r, cx + 0.8f * r, cy + 0.45f * r), 0, 180, true, p);
                c.drawRect(cx - 0.12f * r, cy + 0.4f * r, cx + 0.12f * r, cy + 0.72f * r, p);
                c.drawRect(cx - 0.5f * r, cy + 0.7f * r, cx + 0.5f * r, cy + 0.92f * r, p);
            } else if (uri.endsWith("/hires")) {
                Path d = new Path();
                d.moveTo(cx - r, cy - 0.35f * r);
                d.lineTo(cx - 0.55f * r, cy - 0.85f * r);
                d.lineTo(cx + 0.55f * r, cy - 0.85f * r);
                d.lineTo(cx + r, cy - 0.35f * r);
                d.lineTo(cx, cy + 0.95f * r);
                d.close();
                c.drawPath(d, p);
            } else if (uri.endsWith("/genres")) {
                c.drawOval(new RectF(cx - 0.9f * r, cy + 0.25f * r, cx - 0.1f * r, cy + 0.95f * r), p);
                c.drawOval(new RectF(cx + 0.3f * r, cy + 0.05f * r, cx + r, cy + 0.75f * r), p);
                p.setStyle(Paint.Style.STROKE);
                p.setStrokeWidth(r * 0.18f);
                c.drawLine(cx - 0.17f * r, cy + 0.6f * r, cx - 0.17f * r, cy - 0.8f * r, p);
                c.drawLine(cx + 0.93f * r, cy + 0.4f * r, cx + 0.93f * r, cy - r, p);
                c.drawLine(cx - 0.17f * r, cy - 0.8f * r, cx + 0.93f * r, cy - r, p);
            } else {
                p.setStyle(Paint.Style.STROKE);
                p.setStrokeWidth(r * 0.16f);
                c.drawCircle(cx, cy, r, p);
                c.drawOval(new RectF(cx - 0.45f * r, cy - r, cx + 0.45f * r, cy + r), p);
                c.drawLine(cx - r, cy, cx + r, cy, p);
            }
        }
    }

    // tasti tondi della barra: 0 indietro, 1 inizio, 2 microfono
    static class Glyph extends View {
        final int kind;
        final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG);

        Glyph(Activity a, int kind, Runnable onClick) {
            super(a);
            this.kind = kind;
            setOnClickListener(v -> onClick.run());
        }

        @Override
        protected void onDraw(Canvas c) {
            float w = getWidth(), cx = w / 2f, cy = getHeight() / 2f, r = w / 2f, u = r / 4.2f;
            p.setStyle(Paint.Style.FILL);
            p.setColor(isPressed() ? Color.rgb(74, 66, 104) : FIELD);
            c.drawCircle(cx, cy, r, p);
            p.setColor(Color.WHITE);
            p.setStyle(Paint.Style.STROKE);
            p.setStrokeWidth(u * 0.55f);
            p.setStrokeCap(Paint.Cap.ROUND);
            p.setStrokeJoin(Paint.Join.ROUND);
            if (kind == 0) {
                c.drawLine(cx + 1.6f * u, cy, cx - 1.6f * u, cy, p);
                c.drawLine(cx - 1.6f * u, cy, cx - 0.2f * u, cy - 1.4f * u, p);
                c.drawLine(cx - 1.6f * u, cy, cx - 0.2f * u, cy + 1.4f * u, p);
            } else if (kind == 1) {
                Path h = new Path();
                h.moveTo(cx - 2 * u, cy - 0.2f * u);
                h.lineTo(cx, cy - 2 * u);
                h.lineTo(cx + 2 * u, cy - 0.2f * u);
                h.moveTo(cx - 1.4f * u, cy - 0.7f * u);
                h.lineTo(cx - 1.4f * u, cy + 1.8f * u);
                h.lineTo(cx + 1.4f * u, cy + 1.8f * u);
                h.lineTo(cx + 1.4f * u, cy - 0.7f * u);
                c.drawPath(h, p);
            } else {
                p.setStyle(Paint.Style.FILL);
                c.drawRoundRect(new RectF(cx - 0.8f * u, cy - 2.2f * u, cx + 0.8f * u, cy + 0.6f * u), 0.8f * u, 0.8f * u, p);
                p.setStyle(Paint.Style.STROKE);
                c.drawArc(new RectF(cx - 1.6f * u, cy - 1.4f * u, cx + 1.6f * u, cy + 1.4f * u), 0, 180, false, p);
                c.drawLine(cx, cy + 1.4f * u, cx, cy + 2.3f * u, p);
            }
        }

        @Override
        protected void drawableStateChanged() { super.drawableStateChanged(); invalidate(); }
    }
}
