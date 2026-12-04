package it.volumio.telecomando;

import android.content.Context;
import android.graphics.Canvas;
import android.graphics.Color;
import android.graphics.LinearGradient;
import android.graphics.Paint;
import android.graphics.Path;
import android.graphics.RadialGradient;
import android.graphics.RectF;
import android.graphics.Shader;
import android.view.MotionEvent;
import android.view.View;

/**
 * Pulsante rotondo con icona disegnata (niente immagini): vetro scuro con bordo
 * luminoso, oppure pieno con sfumatura colorata per il tasto principale.
 */
public class IconButton extends View {

    public enum Icon { PLAY, PAUSE, PREV, NEXT, STOP, VOL_DOWN, VOL_UP }

    private Icon icon;
    private final boolean primary;
    private boolean pressed;
    private final Paint fill = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint ring = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint glyph = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Paint stroke = new Paint(Paint.ANTI_ALIAS_FLAG);
    private final Path path = new Path();

    public IconButton(Context c, Icon icon, boolean primary) {
        super(c);
        this.icon = icon;
        this.primary = primary;
        ring.setStyle(Paint.Style.STROKE);
        glyph.setStyle(Paint.Style.FILL);
        glyph.setColor(Color.WHITE);
        stroke.setStyle(Paint.Style.STROKE);
        stroke.setColor(Color.WHITE);
        stroke.setStrokeCap(Paint.Cap.ROUND);
        setClickable(true);
        setFocusable(true);
    }

    public void setIcon(Icon i) {
        if (i != icon) { icon = i; invalidate(); }
    }

    @Override
    public boolean onTouchEvent(MotionEvent e) {
        if (e.getAction() == MotionEvent.ACTION_DOWN) pressLook(true);
        if (e.getAction() == MotionEvent.ACTION_UP || e.getAction() == MotionEvent.ACTION_CANCEL) pressLook(false);
        return super.onTouchEvent(e);
    }

    /** Effetto "tasto schiacciato" (usato anche dai tasti del volume). */
    public void pressLook(boolean down) {
        pressed = down;
        if (down) animate().scaleX(0.92f).scaleY(0.92f).setDuration(80).start();
        else animate().scaleX(1f).scaleY(1f).setDuration(120).start();
        invalidate();
    }

    @Override
    protected void onDraw(Canvas c) {
        float w = getWidth(), h = getHeight();
        float cx = w / 2f, cy = h / 2f, r = Math.min(w, h) / 2f - 4;

        if (primary) {
            fill.setShader(new LinearGradient(0, cy - r, 0, cy + r,
                    pressed ? Color.rgb(40, 170, 130) : Color.rgb(80, 225, 160),
                    pressed ? Color.rgb(20, 110, 140) : Color.rgb(30, 150, 190), Shader.TileMode.CLAMP));
        } else {
            fill.setShader(new RadialGradient(cx, cy - r * 0.4f, r * 1.4f,
                    pressed ? Color.argb(110, 255, 255, 255) : Color.argb(60, 255, 255, 255),
                    Color.argb(18, 255, 255, 255), Shader.TileMode.CLAMP));
        }
        c.drawCircle(cx, cy, r, fill);

        ring.setStrokeWidth(r * 0.035f);
        ring.setShader(new LinearGradient(0, cy - r, 0, cy + r,
                Color.argb(primary ? 160 : 120, 255, 255, 255), Color.argb(20, 255, 255, 255), Shader.TileMode.CLAMP));
        c.drawCircle(cx, cy, r - ring.getStrokeWidth() / 2, ring);

        float s = r * 0.42f; // dimensione dell'icona
        glyph.setShadowLayer(r * 0.08f, 0, r * 0.03f, Color.argb(90, 0, 0, 0));
        stroke.setStrokeWidth(r * 0.09f);
        path.reset();
        switch (icon) {
            case PLAY:
                path.moveTo(cx - s * 0.55f, cy - s * 0.8f);
                path.lineTo(cx + s * 0.85f, cy);
                path.lineTo(cx - s * 0.55f, cy + s * 0.8f);
                path.close();
                c.drawPath(path, glyph);
                break;
            case PAUSE:
                roundRect(c, cx - s * 0.6f, cy - s * 0.75f, cx - s * 0.15f, cy + s * 0.75f, s * 0.12f);
                roundRect(c, cx + s * 0.15f, cy - s * 0.75f, cx + s * 0.6f, cy + s * 0.75f, s * 0.12f);
                break;
            case STOP:
                roundRect(c, cx - s * 0.6f, cy - s * 0.6f, cx + s * 0.6f, cy + s * 0.6f, s * 0.18f);
                break;
            case NEXT:
                triangle(c, cx - s * 0.75f, cy, s * 0.7f, true);
                triangle(c, cx - s * 0.05f, cy, s * 0.7f, true);
                roundRect(c, cx + s * 0.62f, cy - s * 0.62f, cx + s * 0.8f, cy + s * 0.62f, s * 0.08f);
                break;
            case PREV:
                triangle(c, cx + s * 0.75f, cy, s * 0.7f, false);
                triangle(c, cx + s * 0.05f, cy, s * 0.7f, false);
                roundRect(c, cx - s * 0.8f, cy - s * 0.62f, cx - s * 0.62f, cy + s * 0.62f, s * 0.08f);
                break;
            case VOL_DOWN:
            case VOL_UP:
                speaker(c, cx - s * 0.35f, cy, s);
                float ax = cx + s * 0.15f;
                c.drawArc(new RectF(ax - s * 0.35f, cy - s * 0.35f, ax + s * 0.35f, cy + s * 0.35f), -45, 90, false, stroke);
                if (icon == Icon.VOL_UP)
                    c.drawArc(new RectF(ax - s * 0.7f, cy - s * 0.7f, ax + s * 0.7f, cy + s * 0.7f), -45, 90, false, stroke);
                break;
        }
    }

    private void roundRect(Canvas c, float l, float t, float r, float b, float rad) {
        c.drawRoundRect(new RectF(l, t, r, b), rad, rad, glyph);
    }

    /** Triangolo che punta a destra (o a sinistra) con la base in x. */
    private void triangle(Canvas c, float x, float cy, float size, boolean right) {
        Path p = new Path();
        float d = right ? size : -size;
        p.moveTo(x, cy - size * 0.75f);
        p.lineTo(x + d, cy);
        p.lineTo(x, cy + size * 0.75f);
        p.close();
        c.drawPath(p, glyph);
    }

    private void speaker(Canvas c, float x, float cy, float s) {
        Path p = new Path();
        p.moveTo(x - s * 0.55f, cy - s * 0.28f);
        p.lineTo(x - s * 0.2f, cy - s * 0.28f);
        p.lineTo(x + s * 0.25f, cy - s * 0.7f);
        p.lineTo(x + s * 0.25f, cy + s * 0.7f);
        p.lineTo(x - s * 0.2f, cy + s * 0.28f);
        p.lineTo(x - s * 0.55f, cy + s * 0.28f);
        p.close();
        c.drawPath(p, glyph);
    }
}
