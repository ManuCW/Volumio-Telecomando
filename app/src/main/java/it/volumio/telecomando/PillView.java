package it.volumio.telecomando;

import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.LinearGradient;
import android.graphics.Paint;
import android.graphics.Path;
import android.graphics.RectF;
import android.graphics.Shader;
import android.graphics.Typeface;
import android.view.MotionEvent;
import android.view.View;

/** Tasto lungo arrotondato e sfumato, con l'iconetta tonda bianca a sinistra. */
public class PillView extends View {
    public enum Kind { TUBE, RADIO }

    private final String text;
    private final Kind kind;
    private final Paint p = new Paint(Paint.ANTI_ALIAS_FLAG);
    private boolean down;

    public PillView(Context c, String text, Kind kind) {
        super(c);
        this.text = text;
        this.kind = kind;
        setClickable(true);
    }

    @Override
    public boolean onTouchEvent(MotionEvent e) {
        if (e.getActionMasked() == MotionEvent.ACTION_DOWN) { down = true; invalidate(); }
        if (e.getActionMasked() == MotionEvent.ACTION_UP || e.getActionMasked() == MotionEvent.ACTION_CANCEL) { down = false; invalidate(); }
        return super.onTouchEvent(e);
    }

    int c1() { return kind == Kind.TUBE ? Color.rgb(30, 160, 90) : Color.rgb(205, 90, 20); }
    int c2() { return kind == Kind.TUBE ? Color.rgb(90, 210, 130) : Color.rgb(255, 150, 40); }

    @Override
    protected void onDraw(Canvas c) {
        float w = getWidth(), h = getHeight(), r = h / 2f;
        p.setStyle(Paint.Style.FILL);
        p.setShader(new LinearGradient(0, 0, w, 0, c1(), c2(), Shader.TileMode.CLAMP));
        p.setAlpha(down ? 200 : 255);
        c.drawRoundRect(new RectF(0, 0, w, h), r, r, p);
        p.setShader(null);
        p.setAlpha(255);
        // iconetta
        float cx = r, cy = r, ir = h * 0.32f, u = ir / 3.2f;
        p.setColor(Color.WHITE);
        c.drawCircle(cx, cy, ir, p);
        p.setColor(c1());
        if (kind == Kind.TUBE) {
            p.setStyle(Paint.Style.STROKE);
            p.setStrokeWidth(u * 0.75f);
            p.setStrokeCap(Paint.Cap.ROUND);
            c.drawCircle(cx - 0.7f * u, cy - 0.7f * u, 1.5f * u, p);
            c.drawLine(cx + 0.4f * u, cy + 0.4f * u, cx + 2.0f * u, cy + 2.0f * u, p);
            p.setStyle(Paint.Style.FILL);
        } else {
            c.drawCircle(cx, cy - 1.4f * u, 0.5f * u, p);
            Path t = new Path();
            t.moveTo(cx, cy - 1.2f * u);
            t.lineTo(cx - 1.4f * u, cy + 2.2f * u);
            t.lineTo(cx - 0.7f * u, cy + 2.2f * u);
            t.lineTo(cx, cy + 0.4f * u);
            t.lineTo(cx + 0.7f * u, cy + 2.2f * u);
            t.lineTo(cx + 1.4f * u, cy + 2.2f * u);
            t.close();
            c.drawPath(t, p);
        }
        // scritta
        p.setColor(Color.WHITE);
        p.setTypeface(Typeface.DEFAULT_BOLD);
        p.setTextSize(h * 0.33f);
        float tx = h * 0.95f;
        String s = text;
        while (p.measureText(s) > w - tx - r * 0.5f && s.length() > 4) s = s.substring(0, s.length() - 2) + "…";
        Paint.FontMetrics fm = p.getFontMetrics();
        c.drawText(s, tx, cy - (fm.ascent + fm.descent) / 2f, p);
    }
}
