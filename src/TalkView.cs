using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

internal sealed class MessageFeed : Panel
{
  sealed class Line
  {
    internal bool mine, readable;
    internal string text;
    internal Rectangle rect;
  }

  readonly List<Line> entries = new List<Line>();
  internal Action<string> replay;
  internal Action<ContextMenuStrip, Point> showMenu;
  readonly float scale;
  readonly ToolTip tip = new ToolTip();
  int Px(int value)
  {
    return (int)Math.Round(scale * value);
  }

  const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.TextBoxControl | TextFormatFlags.WordBreak;
  internal MessageFeed(float z)
  {
    scale = z;
    DoubleBuffered = true;
    AutoScroll = true;
    BackColor = Color.FromArgb(247, 246, 253);
    tip.SetToolTip(this, "右键可以复制，或听小白读这一句");
  }

  protected override void OnHandleCreated(EventArgs e)
  {
    base.OnHandleCreated(e);
    Arrange();
  }

  internal void Add(bool mine, string text, bool readable = false)
  {
    entries.Add(new Line { mine = mine, text = text, readable = readable && !mine });
    if (entries.Count > 80)
      entries.RemoveAt(0);
    Arrange();
  }

  internal void ClearFeed()
  {
    entries.Clear();
    Arrange();
  }

  internal int Count
  {
    get
    {
      return entries.Count;
    }
  }

  internal string Last
  {
    get
    {
      return Count == 0 ? "" : entries[Count - 1].text;
    }
  }

  void Arrange()
  {
    if (Width < 50 || scale <= 0)
      return;
    int y = Px(12), right = Width - SystemInformation.VerticalScrollBarWidth - Px(9);
    int width = Math.Max(Px(65), right - Px(67));
    foreach (var row in entries)
    {
      Size sz = TextRenderer.MeasureText(row.text, Font, new Size(width, 32760), flags);
      int w = Math.Min(width, sz.Width) + Px(24);
      row.rect = new Rectangle(row.mine ? right - w : Px(14), y, w, Math.Max(Px(34), sz.Height + Px(17)));
      y += row.rect.Height + Px(10);
    }

    AutoScrollMinSize = new Size(0, y + Px(2));
    AutoScrollPosition = new Point(0, Math.Max(0, y - ClientSize.Height + Px(2)));
    Invalidate();
  }

  static GraphicsPath Rounded(Rectangle r, int d)
  {
    var p = new GraphicsPath();
    p.AddArc(r.Left, r.Top, d, d, 180, 90);
    p.AddArc(r.Right - d, r.Top, d, d, -90, 90);
    p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
    p.AddArc(r.Left, r.Bottom - d, d, d, 90, 90);
    p.CloseFigure();
    return p;
  }

  protected override void OnPaint(PaintEventArgs e)
  {
    base.OnPaint(e);
    var g = e.Graphics;
    g.SmoothingMode = SmoothingMode.AntiAlias;
    using (var purple = new SolidBrush(Color.FromArgb(111, 80, 186)))
    using (var edge = new Pen(Color.FromArgb(230, 226, 246), Math.Max(1, scale)))
    {
      foreach (var row in entries)
      {
        Rectangle r = row.rect;
        r.Offset(AutoScrollPosition);
        if (!r.IntersectsWith(e.ClipRectangle))
          continue;
        using (var p = Rounded(r, Px(20)))
        {
          g.FillPath(row.mine ? (Brush)purple : Brushes.White, p);
          if (!row.mine)
            g.DrawPath(edge, p);
        }

        Rectangle box = Rectangle.Inflate(r, -Px(12), -Px(8));
        TextRenderer.DrawText(g, row.text, Font, box, row.mine ? Color.White : Color.FromArgb(49, 39, 76), flags);
      }
    }
  }

  protected override void OnMouseUp(MouseEventArgs e)
  {
    base.OnMouseUp(e);
    if (e.Button != MouseButtons.Right)
      return;
    foreach (var row in entries)
    {
      var r = row.rect;
      r.Offset(AutoScrollPosition);
      if (r.Contains(e.Location))
      {
        var menu = new ContextMenuStrip();
        string s = row.text;
        menu.Items.Add("复制这句话", null, delegate
        {
          try
          {
            Clipboard.SetText(s);
          }
          catch (Exception)
          {
          }
        });
        if (row.readable && replay != null)
          menu.Items.Add("听小白说这句", null, delegate
          {
            replay(s);
          });
        if (showMenu != null)
          showMenu(menu, e.Location);
        else
        {
          menu.Closed += delegate
          {
            menu.Dispose();
          };
          menu.Show(this, e.Location);
        }

        break;
      }
    }
  }

  protected override void Dispose(bool disposing)
  {
    if (disposing)
      tip.Dispose();
    base.Dispose(disposing);
  }
}

internal sealed class ChatEntry : TextBox
{
  bool composing;
  long committed = -500;
  internal bool Composing
  {
    get
    {
      return composing;
    }
  }

  protected override void OnLostFocus(EventArgs e)
  {
    composing = false;
    base.OnLostFocus(e);
  }

  internal bool Choosing
  {
    get
    {
      return composing || Companion.time.ElapsedMilliseconds - committed < 85;
    }
  }

  protected override void WndProc(ref Message msg)
  {
    if (msg.Msg == 0x10D)
      composing = true;
    if (msg.Msg == 0x10E)
    {
      composing = false;
      committed = Companion.time.ElapsedMilliseconds;
    }

    base.WndProc(ref msg);
  }
}

internal sealed class NoteBook : Form
{
  readonly Dialogue chat;
  readonly ListBox list = new ListBox
  {
    IntegralHeight = false,
    BorderStyle = BorderStyle.FixedSingle,
    HorizontalScrollbar = true
  };
  readonly Label info = new Label
  {
    AutoSize = false,
    ForeColor = Color.FromArgb(92, 74, 130)
  };
  readonly TextBox full = new TextBox
  {
    ReadOnly = true,
    Multiline = true,
    BackColor = Color.White,
    BorderStyle = BorderStyle.None,
    ScrollBars = ScrollBars.Vertical
  };
  readonly Button remove = new Button
  {
    Text = "忘记这条"
  }, clear = new Button
  {
    Text = "全部清空"
  }, close = new Button
  {
    Text = "完成",
    DialogResult = DialogResult.OK
  };
  internal bool changed;
  internal NoteBook(Dialogue conversation, float z)
  {
    chat = conversation;
    Text = "小白 · 本机记忆";
    AutoScaleMode = AutoScaleMode.None;
    FormBorderStyle = FormBorderStyle.FixedDialog;
    StartPosition = FormStartPosition.CenterParent;
    MaximizeBox = false;
    MinimizeBox = false;
    Font = new Font("Microsoft YaHei UI", Math.Max(11, 13 * z), FontStyle.Regular, GraphicsUnit.Pixel);
    ClientSize = new Size((int)(354 * z), (int)(349 * z));
    BackColor = Color.FromArgb(249, 247, 255);
    ShowInTaskbar = false;
    TopMost = true;
    CancelButton = close;
    Action<Control, int, int, int, int> add = (c, x, y, w, h) =>
    {
      c.SetBounds((int)(x * z), (int)(y * z), (int)(w * z), (int)(h * z));
      Controls.Add(c);
    };
    add(info, 16, 15, 323, 47);
    add(list, 16, 65, 322, 136);
    add(full, 17, 213, 320, 66);
    add(remove, 15, 297, 102, 34);
    add(clear, 127, 297, 100, 34);
    add(close, 237, 297, 102, 34);
    list.SelectedIndexChanged += delegate
    {
      int i = list.SelectedIndex;
      remove.Enabled = i >= 0;
      full.Text = i >= 0 && i < chat.memory.notes.Count ? chat.memory.notes[i] : "";
    };
    remove.Click += delegate
    {
      if (list.SelectedIndex >= 0)
        Delete(list.SelectedIndex);
    };
    clear.Click += delegate
    {
      Delete(-1);
    };
    UpdateList();
  }

  void UpdateList()
  {
    var db = chat.memory;
    list.Items.Clear();
    full.Text = "";
    info.Text = db.unavailable ? "这份记忆无法读取。请切回保存时的 Windows 账户。" : "只保存你确认过的内容   ·   " + db.notes.Count + "/20\n仅供这台电脑上的当前 Windows 账户使用。";
    for (int i = 0; i < db.notes.Count; i++)
      list.Items.Add((i + 1) + "   " + db.notes[i]);
    remove.Enabled = db.notes.Count > 0;
    clear.Enabled = remove.Enabled || db.unavailable;
    if (remove.Enabled)
      list.SelectedIndex = 0;
    else if (!db.unavailable)
      full.Text = "还没有记忆。对小白说“记住我喜欢葡萄”试试。";
  }

  void Delete(int which)
  {
    if (MessageBox.Show(this, (which == -1 ? "清空全部记忆" : "忘记选中的这条记忆") + "？\n这也会清空当前聊天窗口中的消息。", "小白 · 忘记", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
      return;
    if (chat.memory.Erase(which))
    {
      changed = true;
      chat.recent.Clear();
      UpdateList();
    }
    else
      info.Text = "删除失败，原来的记录还在。";
  }
}
