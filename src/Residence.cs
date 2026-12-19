using System;
using System.Drawing;
using System.Windows.Forms;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Globalization;

internal sealed class Profile
{
  readonly Dictionary<string, string> kv = new Dictionary<string, string>();
  readonly string path;
  internal string Root
  {
    get
    {
      return Path.GetDirectoryName(path);
    }
  }

  bool dirty;
  long last;
  internal Profile(string dir)
  {
    path = Path.Combine(dir, "life.ini");
    try
    {
      if (!File.Exists(path))
        return;
      foreach (string line in File.ReadAllLines(path))
      {
        int split = line.IndexOf('=');
        if (split > 0 && line.Length <= 16000)
          kv[line.Substring(0, split)] = Uri.UnescapeDataString(line.Substring(split + 1));
      }
    }
    catch (Exception)
    {
    }
  }

  internal string Get(string name, string fallback = "")
  {
    string s;
    return kv.TryGetValue(name, out s) ? s : fallback;
  }

  internal int Num(string name, int fallback = 0, int min = 0, int max = 99999999)
  {
    int i;
    return Int32.TryParse(Get(name), out i) && i >= min && i <= max ? i : fallback;
  }

  internal bool Yes(string name, bool initial = true)
  {
    return Get(name, initial ? "1" : "0") == "1";
  }

  internal void Set(string name, object val)
  {
    string s = val is bool ? ((bool)val ? "1" : "0") : Convert.ToString(val, CultureInfo.InvariantCulture);
    if (Get(name, null) != s)
    {
      kv[name] = s;
      dirty = true;
    }
  }

  internal void Flush(bool force = false)
  {
    long now = Companion.time.ElapsedMilliseconds;
    if (!dirty || !force && now - last < 5000)
      return;
    last = now;
    try
    {
      Directory.CreateDirectory(Path.GetDirectoryName(path));
      string temp = path + ".tmp";
      using (var sw = new StreamWriter(temp, false, new UTF8Encoding(false)))
      {
        foreach (var p in kv)
          sw.WriteLine(p.Key + "=" + Uri.EscapeDataString(p.Value));
      }

      if (File.Exists(path))
        File.Replace(temp, path, null);
      else
        File.Move(temp, path);
      dirty = false;
    }
    catch (IOException)
    {
    }
    catch (UnauthorizedAccessException)
    {
    }
  }
}

internal static class SessionStart
{
  // Only the user's explicit menu click calls Change. Never touch an
  // existing shortcut whose target or description does not belong to us.
  const string name = "小白 · 桌面伙伴";
  internal static string Shortcut
  {
    get
    {
      return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "小白-互动伙伴.lnk");
    }
  }

  internal static bool Enabled()
  {
    if (!File.Exists(Shortcut))
      return false;
    try
    {
      dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
      try
      {
        dynamic link = shell.CreateShortcut(Shortcut);
        try
        {
          return link.Description == name && String.Equals(link.TargetPath, Application.ExecutablePath, StringComparison.OrdinalIgnoreCase);
        }
        finally
        {
          Marshal.FinalReleaseComObject(link);
        }
      }
      finally
      {
        Marshal.FinalReleaseComObject(shell);
      }
    }
    catch (Exception)
    {
      return false;
    }
  }

  internal static bool Change(bool enable)
  {
    try
    {
      if (enable)
      {
        if (File.Exists(Shortcut))
          return Enabled();
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
        try
        {
          dynamic link = shell.CreateShortcut(Shortcut);
          try
          {
            link.Description = name;
            link.TargetPath = Application.ExecutablePath;
            link.WorkingDirectory = Path.GetDirectoryName(Application.ExecutablePath);
            link.Save();
          }
          finally
          {
            Marshal.FinalReleaseComObject(link);
          }
        }
        finally
        {
          Marshal.FinalReleaseComObject(shell);
        }
      }
      else if (Enabled())
        File.Delete(Shortcut);
      return Enabled() == enable;
    }
    catch (Exception)
    {
      return false;
    }
  }
}

sealed partial class Gaze
{
  readonly Profile profile;
  Companion.Target solo;
  long unavailable = -1, checkMonitors;
  bool standalone = true;
  readonly ToolStripMenuItem hostState = new ToolStripMenuItem("小白 · 正在连接");
  [DllImport("user32.dll")]
  static extern uint GetDpiForSystem();
  [DllImport("user32.dll")]
  static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")]
  static extern bool GetWindowRect(IntPtr h, out Rectangle r);
  [DllImport("user32.dll")]
  static extern IntPtr GetShellWindow();
  [DllImport("user32.dll")]
  static extern IntPtr GetDesktopWindow();
  [DllImport("user32.dll")]
  static extern int GetClassName(IntPtr h, StringBuilder s, int room);
  static Rectangle Bound(Rectangle r, Rectangle area)
  {
    r.X = Math.Max(area.Left, Math.Min(area.Right - r.Width, r.X));
    r.Y = Math.Max(area.Top, Math.Min(area.Bottom - r.Height, r.Y));
    return r;
  }

  internal static bool CoveredByFullscreen(Rectangle actor)
  {
    var f = GetForegroundWindow();
    if (f == IntPtr.Zero || f == GetShellWindow() || f == GetDesktopWindow())
      return false;
    var cls = new StringBuilder(80);
    GetClassName(f, cls, 80);
    if (cls.ToString() == "Progman" || cls.ToString() == "WorkerW" || cls.ToString() == "Shell_TrayWnd")
      return false;
    Rectangle raw;
    if (!GetWindowRect(f, out raw))
      return false;
    var screen = Screen.FromRectangle(actor).Bounds;
    return raw.X <= screen.Left && raw.Y <= screen.Top && raw.Width >= screen.Right && raw.Height >= screen.Bottom;
  }

  internal void RememberLocation(Rectangle r, int dpi)
  {
    if (r.IsEmpty)
      return;
    profile.Set("x", r.X);
    profile.Set("y", r.Y);
    profile.Set("w", r.Width);
    profile.Set("h", r.Height);
    profile.Set("dpi", dpi);
  }

  internal Companion.Target Independent(long now)
  {
    if (solo == null)
    {
      int dpi = profile.Num("dpi", (int)Math.Max(96u, GetDpiForSystem()), 96, 480);
      int w = profile.Num("w", Math.Max(132, 132 * dpi / 96), 30, 800);
      int h = profile.Num("h", (int)Math.Round(w * 208.0 / 192), 30, 880);
      var a = Screen.PrimaryScreen.WorkingArea;
      var r = new Rectangle(profile.Num("x", a.Right - w - 32, -100000, 100000), profile.Num("y", a.Bottom - h - 60, -100000, 100000), w, h);
      solo = new Companion.Target
      {
        solo = true,
        pid = -1,
        status = Mode.None,
        dpi = dpi,
        bounds = Bound(r, Screen.FromRectangle(r).WorkingArea)
      };
    }

    if (now >= checkMonitors)
    {
      checkMonitors = now + 2000;
      solo.bounds = Bound(solo.bounds, Screen.FromRectangle(solo.bounds).WorkingArea);
    }

    solo.seen = now;
    return solo;
  }

  internal Companion.Target PickHost(Companion.Target raw, long now)
  {
    if (raw != null && now - raw.seen < 1900 && Companion.Visible(raw.window))
    {
      unavailable = -1;
      solo = null;
      if (!raw.editing && now >= settleUntil && last != raw.bounds)
        RememberLocation(raw.bounds, raw.dpi);
      return raw;
    }

    if (unavailable < 0)
      unavailable = now;
    if (!standalone)
      return null;
    if (solo == null && now - unavailable < (last.IsEmpty ? 840 : 1250))
      return null;
    return Independent(now);
  }

  internal void UpdateHost(long now)
  {
    var prior = Companion.target;
    var chosen = PickHost(Companion.located, now);
    if (prior != null && chosen != null && (prior.window != chosen.window || prior.pid != chosen.pid))
    {
      Clear();
      card.Reset();
      last = Rectangle.Empty;
      ReleaseFrames();
    }

    Companion.target = chosen;
    profile.Flush();
  }

  void SetupResidence()
  {
    standalone = profile.Yes("standalone");
    menu.Items.Add(hostState);
    hostState.Enabled = false;
    var desktop = new ToolStripMenuItem("桌面设置");
    menu.Items.Add(desktop);
    var soloOption = new ToolStripMenuItem("离开 Codex 后独立陪伴")
    {
      CheckOnClick = true,
      Checked = standalone
    };
    soloOption.CheckedChanged += delegate
    {
      standalone = soloOption.Checked;
      profile.Set("standalone", standalone);
      profile.Flush(true);
    };
    desktop.DropDownItems.Add(soloOption);
    var startAtLogin = new ToolStripMenuItem("登录 Windows 时启动")
    {
      Checked = SessionStart.Enabled()
    };
    startAtLogin.Click += delegate
    {
      bool ok = SessionStart.Change(!startAtLogin.Checked);
      startAtLogin.Checked = SessionStart.Enabled();
      if (!ok)
        MessageBox.Show("启动文件夹不可写，或已有同名快捷方式。原有文件已保留。", "小白 · 桌面设置");
    };
    desktop.DropDownItems.Add(startAtLogin);
    var locate = desktop.DropDownItems.Add("回到主屏幕", null, delegate
    {
      var t = Companion.target;
      if (t == null || t.editing || paused)
        return;
      var a = Screen.PrimaryScreen.WorkingArea;
      CommitMove(t, new Rectangle(a.Right - t.bounds.Width - 42, a.Bottom - t.bounds.Height - 38, t.bounds.Width, t.bounds.Height), Companion.time.ElapsedMilliseconds);
    });
    menu.Opening += delegate
    {
      var t = Companion.target;
      hostState.Text = paused ? "小白 · 已暂停" : t == null ? "小白 · 等待原生伙伴" : t.solo ? "小白 · 独立陪伴" : "小白 · 已关联 Codex";
      locate.Enabled = t != null && !paused;
    };
    SetupExtraDesktop(desktop);
    menu.Items.Add(new ToolStripSeparator());
  }

  partial void SetupExtraDesktop(ToolStripMenuItem desktop);
}
