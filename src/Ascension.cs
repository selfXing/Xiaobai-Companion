using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed partial class Dragon
{
  internal long fumble = -1;
  internal bool Fumbled
  {
    get
    {
      return spell == Spell.Fizzle || fumble >= 0 && now >= fumble;
    }
  }

  internal float AshTime
  {
    get
    {
      return spell == Spell.Fizzle ? age : (now - fumble) * .001f;
    }
  }

  internal bool Changing
  {
    get
    {
      return spell == Spell.Ascend || spell == Spell.Trial;
    }
  }

  internal bool Grown
  {
    get
    {
      return Changing && age >= .72f && remaining > .72f;
    }
  }

  internal bool FarLayer
  {
    get
    {
      return spell == Spell.Comets || spell == Spell.Warp && !warped || spell == Spell.Ink;
    }
  }

  internal bool RearLayer
  {
    get
    {
      return spell == Spell.Awaken || spell == Spell.Twins || Changing || spell == Spell.Nova;
    }
  }

  internal int fireColor;
  internal Bitmap[] minis;
  internal void Twins(Skin skin)
  {
    if (minis != null)
      return;
    minis = new Bitmap[6];
    for (int i = 0; i < minis.Length; i++)
      minis[i] = skin.Render(i < 4 ? 156 + i : i == 4 ? 54 : 55, new Size(144, 156));
  }

  internal void ReleaseTwins()
  {
    if (minis == null)
      return;
    foreach (var b in minis)
      b.Dispose();
    minis = null;
  }

  internal void Accident()
  {
    if (spell != Spell.Frost && spell != Spell.Breath && spell != Spell.Spark || bonus)
      return;
    fumble = end - 170;
    end = fumble + 3040;
  }

  internal int AshPose()
  {
    float t = AshTime;
    return t < .93f ? 148 : t < 2.23f ? 149 + (int)((t - .93f) / .115f) % 2 : 151;
  }

  internal int AscendedPose()
  {
    if (!Grown)
      return age < .72f ? 63 : 54;
    if (age < 1.38f)
      return 164;
    if (remaining < 1.6f)
      return 169;
    float f = (age - 1.38f) % 6.3f;
    return f < .63f ? 165 : f < 2.2f ? 166 : f < 3.4f ? 167 : f < 4.71f ? 168 : f < 5.48f ? 167 : f < 6.04f ? 166 : 165;
  }

  internal Rectangle Larger(Rectangle r)
  {
    var a = Screen.FromRectangle(r).WorkingArea;
    float scale = Math.Min(1.56f, Math.Min(a.Height / (float)r.Height, a.Width / (float)r.Width));
    int w = (int)(r.Width * scale), h = (int)(r.Height * scale);
    return new Rectangle(Math.Max(a.Left, Math.Min(a.Right - w, r.Left + (r.Width - w) / 2)), Math.Max(a.Top, Math.Min(a.Bottom - h, r.Bottom - h)), w, h);
  }

  internal readonly Point[] ink = new Point[48];
  internal readonly long[] stamps = new long[48];
  internal int inkCount;
  internal float fireX, fireY;
  void TrailFire(Point cursor, Rectangle actor, long dt)
  {
    float x = (cursor.X - actor.X) * 192f / actor.Width, y = (cursor.Y - actor.Y) * 208f / actor.Height;
    if (x > 107)
      left = false;
    else if (x < 85)
      left = true;
    if (inkCount == 0)
    {
      fireX = x;
      fireY = y;
      orbit = cursor;
    }

    float follow = 1 - (float)Math.Exp(-dt / 40.0);
    fireX += (x - fireX) * follow;
    fireY += (y - fireY) * follow;
    aim = Cap((y - 101) * .46f, -53, 53);
    orbit = cursor;
    if (inkCount >= ink.Length)
      inkCount = ink.Length - 1;
    for (int i = inkCount; i > 0; i--)
    {
      ink[i] = ink[i - 1];
      stamps[i] = stamps[i - 1];
    }

    ink[0] = cursor;
    stamps[0] = now;
    inkCount++;
  }
}

internal static partial class Arcana
{
  static readonly Color[] rose =
  {
    Color.FromArgb(131, 32, 122),
    Color.FromArgb(229, 45, 140),
    Pink,
    Color.FromArgb(255, 216, 221),
    White
  };
  static readonly Color[] azure =
  {
    Color.FromArgb(30, 80, 173),
    Color.FromArgb(53, 151, 232),
    Aqua,
    Color.FromArgb(205, 245, 255),
    White
  };
  static Color[] Palette(Dragon d)
  {
    return d.fireColor == 1 ? rose : d.fireColor == 2 ? azure : flameColors;
  }

  static void DrawInk(Graphics g, Dragon d)
  {
    var c = Palette(d);
    for (int k = d.inkCount - 1; k >= 1; k--)
    {
      float v = (d.now - d.stamps[k]) / 1050f, q = (1 - E(v)) * E(d.remaining / .55f);
      if (q <= 0)
        continue;
      float x = (d.ink[k].X - d.orbit.X) * 192f / d.box.Width, y = (d.ink[k].Y - d.orbit.Y) * 208f / d.box.Height;
      float xx = (d.ink[k - 1].X - d.orbit.X) * 192f / d.box.Width, yy = (d.ink[k - 1].Y - d.orbit.Y) * 208f / d.box.Height;
      if (Math.Abs(x - xx) + Math.Abs(y - yy) > 240)
        continue;
      Line(g, x, y, xx, yy, q * 12, c[0], .41f * q);
      Line(g, x, y, xx, yy, q * 6, c[1], .93f * q);
      Line(g, x, y, xx, yy, q * 2, c[3], q);
      if (k % 3 == 0 && !d.soft)
        Gem(g, x + 4 * Sin(v * 21), y - v * 29, 4 * q, c[2], q, 11 * v);
    }

    float a = E(d.remaining / .33f) * E(d.age / .28f);
    Halo(g, 0, 0, 20, c[1], .75f * a);
    Gem(g, 0, 0, 7, c[3], a, d.age * 3);
  }

  static void Brush(Graphics g, Dragon d)
  {
    float x = d.left ? (d.aim > 33 ? 80 : d.aim < -33 ? 73.5f : 74.5f) : (d.aim > 33 ? 117 : 120.5f);
    float y = d.aim > 33 ? 108 : d.left ? (d.aim < -33 ? 97 : 103) : (d.aim < -33 ? 94 : 99.5f);
    float dx = d.fireX - x, dy = d.fireY - y;
    float t = d.age, sz = E(t / .3f) * E(d.remaining / .39f);
    float dist = Math.Min(218, (float)Math.Sqrt(dx * dx + dy * dy));
    var c = Palette(d);
    Horns(g, .82f * sz, t, c[1], true, d.left ? -1 : 1);
    if (dist < 22 || d.left && dx > 0 || !d.left && dx < 0)
      return;
    float a = (float)Math.Atan2(dy, dx);
    var state = g.Save();
    g.TranslateTransform(x, y);
    g.RotateTransform(a * 360 / Tau);
    float len = dist * sz;
    for (int k = 16; k > 0; k--)
    {
      float u = k / 16f, v = Sin(u * 3.142f);
      float h = Sin(10 * u - 12 * t) * v * 7;
      float h2 = Sin(10 * (u - 1 / 16f) - 12 * t) * Sin((u - 1 / 16f) * 3.142f) * 7;
      for (int m = 0; m < 3; m++)
        Line(g, len * u, h, len * (u - .0625f), h2, (3 - m) * (1.1f + v * 2.2f), c[1 + m], sz * (.7f + m * .12f));
      if (k % 3 == 1 && !d.soft)
        Gem(g, len * u, h + Sin(k + t * 4) * 10, 3, c[2], sz, t + k);
    }

    Gem(g, len, 0, 7, c[3], sz, t);
    g.Restore(state);
  }

  static void Snow(Graphics g, float x, float y, float size, float angle, Color c, float opacity)
  {
    for (int k = 0; k < 6; k++)
    {
      float a = angle + Tau * k / 6, dx = Cos(a) * size, dy = Sin(a) * size;
      Line(g, x, y, x + dx, y + dy, size * .08f + .42f, c, opacity);
      if (size > 5)
      {
        for (int m = -1; m <= 1; m += 2)
          Line(g, x + dx * .53f, y + dy * .53f, x + dx * .78f + dy * .2f * m, y + dy * .78f - dx * .2f * m, size * .078f, c, opacity);
      }
    }

    Disk(g, x, y, size * .16f, White, opacity);
  }

  static void Ice(Graphics g, Dragon d)
  {
    float t = d.age, a = E(t / .36f) * E(d.remaining / .81f);
    Horns(g, a, t, Aqua, d.soft, d.left ? -1 : 1);
    float x = d.left ? (d.aim > 33 ? 80 : d.aim < -33 ? 73.5f : 74.5f) : (d.aim > 33 ? 117 : 120.5f);
    float y = d.aim > 33 ? 108 : d.left ? (d.aim < -33 ? 97 : 103) : (d.aim < -33 ? 94 : 99.5f);
    var state = g.Save();
    g.TranslateTransform(x, y);
    if (d.left)
      g.ScaleTransform(-1, 1);
    float reach = d.reach * .9f;
    g.RotateTransform((float)Math.Atan2(d.aim, reach) * 360 / Tau);
    float intro = E(t / .56f), outro = E((t - 2.04f) / .6f);
    if (t < 2.64f)
      Jet(g, t * .65f, reach, outro, intro, .41f, d.soft, azure);
    for (int i = 0; i < (d.soft ? 12 : 34); i++)
    {
      float u = Frac(t * (.48f + .37f * Seed(i + 2)) + Seed(i));
      if (u > intro || u < outro)
        continue;
      float dy = Sin(u * 8 + t * 3 + i) * (15 + 39 * u) * u - 3;
      Snow(g, u * reach, dy, 3 + 7 * Seed(i + 10), t * 2 + i, i % 2 == 0 ? White : Aqua, Sin(u * 3.14f) * a);
    }

    float q = E((t - .41f) / .62f) * E(d.remaining / .81f);
    Halo(g, reach, -3, 56, Aqua, .76f * q);
    for (int i = 0; i < 9; i++)
    {
      float f = Tau * i / 9 + t * .17f, r = (19 + 22 * Seed(i)) * q;
      var pts = new[]
      {
        P(reach, -3),
        P(reach + r * Cos(f - .32f) * .57f, -3 + r * Sin(f - .32f) * .57f),
        P(reach + r * Cos(f), -3 + r * Sin(f)),
        P(reach + r * Cos(f + .31f) * .56f, -3 + r * Sin(f + .31f) * .56f)
      };
      using (var brush = new SolidBrush(A(i % 2 == 0 ? Aqua : azure[1], q * .85f)))
        g.FillPolygon(brush, pts);
      using (var pen = new Pen(A(White, q * .86f), 1))
        g.DrawPolygon(pen, pts);
    }

    Snow(g, reach, -3, 19 * q, -t * .31f, White, q);
    Burst(g, reach, -3, (t - 2.33f) / 1.16f, 65, d.soft ? 7 : 21, Aqua);
    g.Restore(state);
  }

  static void Shower(Graphics g, Dragon d)
  {
    float t = d.age, fade = E(t / .52f) * E(d.remaining / .85f);
    for (int i = 0; i < (d.soft ? 17 : 35); i++)
    {
      float seed = Seed(i + 53), v = Frac(t * (.26f + seed * .43f) + Seed(i + 103));
      float x = -207 + 845 * Seed(i + 3) - 223 * v;
      float y = -127 + 394 * v + 16 * seed;
      float a = fade * Sin(v * 3.14159f);
      if (x > 32 && x < 160 && y > 34 && y < 170)
        a *= .19f;
      var c = i % 3 == 0 ? Gold : i % 3 == 1 ? Aqua : Lilac;
      for (int k = 0; k < 6; k++)
      {
        float trail = k * (3 + 4 * seed);
        Line(g, x + .59f * trail, y - trail, x + .59f * (trail + 6), y - trail - 6, 1 + 2.1f * seed, c, a * (6 - k) * .138f);
      }

      if (seed > .64f)
        Halo(g, x, y, 16, c, a * .69f);
      Gem(g, x, y, 3 + 5.7f * seed, c, a, v * 2 + seed, i % 4 == 0);
    }

    for (int j = 0; j < 4; j++)
      Burst(g, 96 + (j % 2 == 1 ? 1 : -1) * (121 + 49 * Seed(j)), 65 + 65 * Cos(j * 12.591f + 2 * j), (t - .8f - 1.8f * j) / 1.3f, 45, 12, j % 2 == 0 ? Gold : Lilac);
  }

  static void LittleOnes(Graphics g, Dragon d, bool behind)
  {
    if (d.minis == null)
      return;
    float t = d.age, q = E(t / .68f) * E(d.remaining / .87f);
    float room = Math.Min((d.box.Left - d.desktop.Left) * 192f / d.box.Width + 96, (d.desktop.Right - d.box.Right) * 192f / d.box.Width + 96);
    float radius = Dragon.Cap(room - 36, 65, 114);
    for (int k = 0; k < 2; k++)
    {
      float f = t * 2.09f + k * 3.14159f;
      bool rear = Sin(f) < 0;
      if (rear != behind)
        continue;
      float size = (76 + 12 * Sin(f)) * q;
      float x = 96 + radius * Cos(f) * q, y = 115 + q * (46 * Sin(f) + 18 * Sin(2 * f) - 23 + 7 * Sin(t * 6 + k));
      if (size <= 1)
        continue;
      Color c = k == 0 ? Gold : Aqua;
      if (!d.soft)
        for (int i = 1; i <= 6; i++)
        {
          float old = f - .043f * i;
          Gem(g, 96 + radius * Cos(old) * q, y + (Sin(old) - Sin(f)) * 41 + q * 5, 4.5f - i * .54f, c, q * (1 - i * .13f), old);
        }

      int frame = d.remaining < 1.4f ? 4 + k : (int)(t * 8 + k * 2) % 4;
      g.DrawImage(d.minis[frame], new RectangleF(x - size * .5f, y - size * .54f, size, size * 208 / 192));
      Gem(g, x + size * .18f, y - size * .33f, size * .065f, c, q, t);
    }
  }

  static void Ash(Graphics g, Dragon d)
  {
    float t = d.AshTime;
    Burst(g, 96, 102, t / .74f, 71, 17, Orchid);
    for (int i = 0; i < (d.soft ? 8 : 24); i++)
    {
      float a = Tau * i / 24, r = 19 + Seed(i) * 69;
      float u = C(t / (.84f + Seed(i + 71)));
      float x = 96 + r * Cos(a) * u, y = 104 + (r * Sin(a) - 38) * u;
      Disk(g, x, y, (6 + Seed(i + 2) * 13) * (1 - u), Color.FromArgb(103, 95, 121), .69f * (1 - u));
      if (t > 1 && t < 2.55f)
      {
        float f = Frac((t - 1) * 1.9f + Seed(i + 43));
        float s = i % 2 == 0 ? -1 : 1;
        Disk(g, 96 + s * (38 + f * 55), 75 + 55 * Seed(i) + f * f * 48, 1.3f + 2 * Seed(i + 9), Color.FromArgb(91, 75, 106), .78f * (1 - f));
      }
    }

    if (t >= 2.21f)
      for (int i = 0; i < 5; i++)
        Gem(g, i % 2 == 0 ? 35 : 155, 41 + i * 22, 6, Gold, E(d.remaining / .41f), t + i);
  }

  static void Transform(Graphics g, Dragon d, bool rear)
  {
    float t = d.age, u = Math.Min(t, d.remaining), op = E(u / .43f);
    if (rear)
    {
      float k = E((u - .53f) / .61f);
      Glyph(g, 96, 91, 83, k, t, false);
      for (int i = 0; i < 10; i++)
      {
        float angle = Tau * i / 10 + t * .44f;
        Gem(g, 96 + 104 * Cos(angle), 102 + 99 * Sin(angle), 4 + 2 * Sin(7 * t + i), i % 2 == 1 ? Gold : Aqua, k, angle);
      }

      return;
    }

    float veil = 1 - E(Math.Abs(u - .72f) / .47f);
    for (int i = 0; i < 3; i++)
      Halo(g, 96, 43 + 58 * i, 89, Lilac, veil * .95f);
    for (int i = 0; i < (d.soft ? 9 : 24); i++)
    {
      float f = Frac(.53f * t + Seed(i + 3)), angle = f * 7 + i * Tau / 8 + t * 1.2f;
      float xx = 96 + Cos(angle) * (71 + 10 * Sin(t + 2 * i));
      float a = Sin(f * 3.14159f) * op;
      if (Math.Abs(xx - 96) < 31)
        a *= .27f;
      Gem(g, xx, 221 - 232 * f, 3 + 3 * Seed(i), i % 3 == 0 ? Gold : White, a, angle);
    }

    if (u < 1.58f)
      Burst(g, 96, 98, (u - .42f) / 1.11f, 97, d.soft ? 11 : 22, Orchid);
  }

  static void Nova(Graphics g, Dragon d, bool rear)
  {
    float t = d.age, q = E(t / .73f) * E(d.remaining / .76f);
    if (rear)
    {
      WingAura(g, d);
      Glyph(g, 96, 112, 104, q, t * .65f, true);
      return;
    }

    Horns(g, q, t, Gold, d.soft);
    for (int i = 0; i < 6; i++)
    {
      float angle = t * 1.5f + Tau * i / 6;
      float x = 96 + 136 * Cos(angle) * q, y = 113 + 87 * Sin(angle) * q;
      Halo(g, x, y, 22, Gold, q * .87f);
      Gem(g, x, y, 10, Gold, q, angle, true);
      if (!d.soft)
        Burst(g, x, y, Frac(.69f * t + i * .21f), 32, 9, Lilac);
    }
  }

  static void WingAura(Graphics g, Dragon d)
  {
    float e = E(d.age / .67f) * E(d.remaining / .86f);
    for (int i = 0; i < 2; i++)
    {
      var s = g.Save();
      g.TranslateTransform(96, 0);
      if (i == 0)
        g.ScaleTransform(-1, 1);
      Wing(g, d.age, e, d.soft, WingSpan(d, i == 0));
      g.Restore(s);
    }
  }
}
