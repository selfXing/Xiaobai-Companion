using System;
using System.Drawing;
using System.Windows.Forms;
using System.Threading;
using System.Threading.Tasks;

internal sealed partial class ChatWindow : Form
{
  readonly Dialogue chat;
  readonly MessageFeed messages;
  readonly ChatEntry input = new ChatEntry
  {
    Multiline = true,
    AcceptsReturn = true,
    ScrollBars = ScrollBars.Vertical,
    MaxLength = 280,
    BorderStyle = BorderStyle.None
  };
  readonly ChatRoute route;
  readonly System.Windows.Forms.Timer linkTimer = new System.Windows.Forms.Timer
  {
    Interval = 1600
  };
  readonly Button modeSwitch = new Button(), tone = new Button();
  readonly Button[] quick = new Button[4];
  const string emptyHint = "先在输入框里写点什么吧。";
  readonly ToolTip help = new ToolTip();
  bool wasLinked, localDraft;
  string lastOrigin = "";
  readonly CheckBox read = new CheckBox
  {
    Text = "朗读",
    AutoSize = false
  };
  readonly Label sub = new Label(), hint = new Label();
  readonly Button send = new Button(), book = new Button(), mic = new Button();
  readonly PictureBox avatar = new PictureBox
  {
    SizeMode = PictureBoxSizeMode.Zoom
  };
  static readonly Color violet = Color.FromArgb(108, 76, 187), ink = Color.FromArgb(51, 41, 76), muted = Color.FromArgb(105, 91, 133), light = Color.FromArgb(242, 238, 255);
  readonly float z;
  CancellationTokenSource pending;
  bool busy, ended;
  internal Action answered;
  readonly Font label, title, regular;
  readonly Icon own;
  void Put(Control c, int x, int y, int w, int h)
  {
    c.SetBounds((int)Math.Round(x * z), (int)Math.Round(y * z), (int)Math.Round(w * z), (int)Math.Round(h * z));
    Controls.Add(c);
  }

  void Style(Button b, string text, bool main = false)
  {
    b.Text = text;
    b.FlatStyle = FlatStyle.Flat;
    b.FlatAppearance.BorderSize = 0;
    b.Font = label;
    b.BackColor = main ? violet : light;
    b.ForeColor = main ? Color.White : violet;
    b.Cursor = Cursors.Hand;
    b.FlatAppearance.MouseOverBackColor = main ? Color.FromArgb(91, 60, 168) : Color.FromArgb(232, 225, 252);
    b.EnabledChanged += delegate
    {
      if (ended)
        return;
      b.BackColor = b.Enabled ? (main ? violet : light) : Color.FromArgb(244, 244, 247);
      b.ForeColor = b.Enabled ? (main ? Color.White : violet) : Color.FromArgb(150, 145, 160);
    };
  }

  internal ChatWindow(Dialogue dialogue, Skin skin, float zoom, Rectangle pet)
  {
    chat = dialogue;
    route = new ChatRoute(chat);
    route.RefreshHost();
    wasLinked = route.Linked;
    Rectangle work = Screen.FromRectangle(pet).WorkingArea;
    z = Math.Max(.82f, Math.Min(Math.Min(zoom, 2.5f), Math.Min((work.Width - 32) / 386f, (work.Height - 65) / 486f)));
    Font = regular = new Font("Microsoft YaHei UI", 13.5f * z, FontStyle.Regular, GraphicsUnit.Pixel);
    label = new Font("Microsoft YaHei UI", 12 * z, FontStyle.Regular, GraphicsUnit.Pixel);
    title = new Font("Microsoft YaHei UI", 16.6f * z, FontStyle.Bold, GraphicsUnit.Pixel);
    Text = "小白 · 悄悄话";
    StartPosition = FormStartPosition.Manual;
    AutoScaleMode = AutoScaleMode.None;
    BackColor = Color.White;
    ForeColor = ink;
    FormBorderStyle = FormBorderStyle.FixedSingle;
    ShowInTaskbar = true;
    TopMost = true;
    MaximizeBox = false;
    MinimizeBox = true;
    ClientSize = new Size((int)(386 * z), (int)(486 * z));
    Icon = own = skin.Tray();
    avatar.Image = skin.Render(55, new Size(130, 141));
    Put(avatar, 11, 6, 49, 55);
    Put(new Label { Text = "小白", Font = title, TextAlign = ContentAlignment.MiddleLeft }, 68, 7, 50, 25);
    sub.Font = label;
    sub.ForeColor = muted;
    sub.AutoEllipsis = true;
    sub.TextAlign = ContentAlignment.MiddleLeft;
    Put(sub, 69, 32, 180, 23);
    Style(tone, "声线");
    Put(tone, 250, 16, 60, 31);
    Style(book, "记忆");
    Put(book, 317, 16, 55, 31);
    messages = new MessageFeed(z)
    {
      Font = Font,
      TabStop = false
    };
    Put(messages, 0, 66, 386, 219);
    string[] samples =
    {
      "陪伴记录",
      "变身预览",
      "记住…",
      "玩法"
    };
    for (int i = 0; i < samples.Length; i++)
    {
      int k = i;
      var b = quick[i] = new Button();
      Style(b, samples[k]);
      Put(b, 13 + i * 92, 295, 84, 28);
      b.Click += delegate
      {
        if (busy || recognizer != null)
          return;
        if (k == 2)
        {
          if (!input.Text.StartsWith("记住"))
          {
            if (input.TextLength > input.MaxLength - 2)
            {
              Status("内容太长了，一条记忆最多 96 个字。");
              AfterClick();
              return;
            }

            input.Text = "记住" + input.Text;
          }

          input.Select(input.TextLength, 0);
          Status("输入想记住的内容，核对后再点发送。");
          AfterClick();
          return;
        }

        PostLine(k == 3 ? "你会什么" : samples[k], true);
      };
    }

    input.ForeColor = ink;
    input.Font = regular;
    input.TabIndex = 0;
    Put(input, 19, 341, 348, 52);
    Style(mic, "按住说话");
    Put(mic, 13, 413, 86, 34);
    Style(modeSwitch, "自动切换 ▾");
    Put(modeSwitch, 107, 413, 100, 34);
    read.Font = label;
    read.ForeColor = muted;
    Put(read, 220, 414, 67, 32);
    Style(send, "发送", true);
    Put(send, 294, 413, 78, 34);
    hint.Font = label;
    hint.ForeColor = muted;
    hint.TextAlign = ContentAlignment.MiddleLeft;
    hint.AutoEllipsis = true;
    Put(hint, 13, 451, 360, 26);
    help.SetToolTip(input, "回车发送，Shift + 回车换行。回答时可以接着打字。");
    help.SetToolTip(modeSwitch, "自动切换、只用本机或简单模式。记忆和技能指令由本机处理。");
    help.SetToolTip(tone, "试听或切换小白的声音");
    help.SetToolTip(book, "查看或删除这台电脑上保存的记忆");
    help.SetToolTip(read, "本次对话中，用本机语音朗读小白的新回复");
    modeSwitch.Click += delegate
    {
      ModeMenu();
    };
    input.TextChanged += delegate
    {
      if (hint.Text == emptyHint && input.TextLength > 0)
        Status(null);
      bool protect = input.TextLength > 0 && (localDraft || !route.Linked || live.Active && !liveMayLink);
      if (protect != localDraft)
      {
        localDraft = protect;
        if (!busy && recognizer == null)
        {
          RefreshHeader();
          Status(null);
        }
      }
    };
    input.KeyDown += delegate (object sender, KeyEventArgs e)
    {
      if (e.KeyCode == Keys.Enter && !e.Shift && !e.Control && !input.Choosing)
      {
        e.SuppressKeyPress = true;
        if (!busy)
          Submit();
      }
    };
    send.Click += delegate
    {
      if (busy)
      {
        if (pending != null)
        {
          pending.Cancel();
          Status("正在停止…");
        }
      }
      else
        Submit();
    };
    book.Click += delegate
    {
      if (busy || recognizer != null || live.Active)
        return;
      insideBook = true;
      StopPlayback();
      try
      {
        using (var editor = new NoteBook(chat, z))
        {
          editor.ShowDialog(this);
          if (editor.changed)
          {
            ShowNote(null);
            messages.ClearFeed();
            route.ResetCloud();
            chat.recent.Clear();
            lastOrigin = "";
            messages.Add(false, "记忆清单已更新，我们重新开始聊吧。");
            RefreshHeader();
            Status(null);
          }
        }
      }
      finally
      {
        insideBook = false;
        AfterClick();
      }
    };
    AttachVoice();
    AttachLive();
    AttachHeart();
    InstallFocus();
    InstallPerformance(skin);
    linkTimer.Tick += delegate
    {
      CheckLink();
      VisitToday();
    };
    Shown += delegate
    {
      linkTimer.Start();
    };
    Activated += delegate
    {
      CheckLink();
    };
    messages.Add(false, chat.friend.Hello, true);
    RefreshHeader();
    Status(null);
    Bounds = Gaze.Beside(pet, Width, Height);
  }

  protected override void OnPaint(PaintEventArgs e)
  {
    base.OnPaint(e);
    if (input == null || input.Width < 10)
      return;
    var r = Rectangle.Inflate(input.Bounds, (int)(6 * z), (int)(7 * z));
    using (var p = new Pen(input.Focused ? Color.FromArgb(186, 164, 236) : Color.FromArgb(225, 217, 246), Math.Max(1, z)))
      e.Graphics.DrawRectangle(p, r);
  }

  void ModeMenu()
  {
    if (busy || recognizer != null)
      return;
    var menu = new ContextMenuStrip
    {
      Font = Font,
      ShowCheckMargin = true
    };
    string[] modes =
    {
      "自动切换    Codex / 本机",
      "只用本机    Qwen",
      "简单模式    不调用模型"
    };
    for (int i = 0; i < modes.Length; i++)
    {
      ChatPath value = (ChatPath)i;
      var item = new ToolStripMenuItem(modes[i])
      {
        Checked = route.select == value
      };
      item.Click += delegate
      {
        route.Change(value);
        wasLinked = route.Linked;
        localDraft = input.TextLength > 0 && !wasLinked;
        lastOrigin = "";
        RefreshHeader();
        Status(null);
      };
      menu.Items.Add(item);
    }

    MenuPopup(menu, modeSwitch);
  }

  void CheckLink()
  {
    if (ended || busy || insideBook || choosingMenu || WindowState == FormWindowState.Minimized)
      return;
    route.RefreshHost();
    bool live = route.Linked;
    if (live != wasLinked)
    {
      if (!live && input.TextLength > 0)
        localDraft = true;
      wasLinked = live;
      lastOrigin = "";
      if (recognizer == null)
        Status(null);
      RefreshHeader();
    }
  }

  bool UseOnline
  {
    get
    {
      return route.Linked && (live.Active ? liveMayLink : !localDraft);
    }
  }

  void Status(string text)
  {
    string normal = UseOnline ? "普通消息经 Codex 发送，使用账号额度   ·   可切换只用本机" : route.Cooling ? "暂用本机，稍后自动重试   ·   也可以重新选自动切换" : route.select == ChatPath.Simple ? "简单模式   ·   只用本机指令和预设回复" : !chat.model.Available ? "未找到本机模型，暂用简单模式" : localDraft && route.Linked ? "这条草稿仍留在本机，下条自动使用 Codex" : "本机处理   ·   回车发送，Shift + 回车换行";
    if (live.Active)
      normal = "语聊自动朗读   ·   最小化、锁屏或空闲 2 分钟后关闭";
    hint.Text = text ?? normal;
    help.SetToolTip(hint, (lastOrigin == "" ? "" : lastOrigin + "\n") + normal);
  }

  void RefreshHeader()
  {
    modeSwitch.Text = live.Active ? (liveMayLink ? "跟随模式" : "只用本机") : route.select == ChatPath.Automatic ? "自动切换 ▾" : route.select == ChatPath.Local ? "只用本机 ▾" : "简单模式 ▾";
    string which = UseOnline ? ("Codex" + (route.lastModel == "" ? "" : " · " + route.lastModel)) : route.CanRun && chat.model.Available ? "本机 · Qwen 2.5" : "简单模式";
    sub.Text = which;
    help.SetToolTip(nature, Character.personalities[chat.friend.Nature] + " · 性格和记忆设置");
    help.SetToolTip(sub, which + "\n" + chat.friend.RankName + " · " + chat.friend.Mood);
  }

  void EnableQuick(bool enabled)
  {
    foreach (var b in quick)
      b.Enabled = enabled;
  }

  void Busy(bool on)
  {
    busy = on;
    EnableQuick(!on);
    book.Enabled = mic.Enabled = modeSwitch.Enabled = !on;
    send.Text = on ? "停止" : "发送";
    if (!on)
      Status(null);
    nature.Enabled = !on && !live.Active;
    liveButton.Enabled = live.Active || !on;
    if (live.Active || !on)
      LiveControls();
  }

  void Submit()
  {
    if (ended || busy || recognizer != null || input.Composing)
      return;
    string q = LocalBrain.Clean(input.Text, 280);
    if (q.Length == 0)
    {
      Status(emptyHint);
      AfterClick();
      return;
    }

    if (live.Active)
    {
      if (!liveMayLink)
        localDraft = true;
      StopLive("切回文字，麦克风已关。");
    }

    PostLine(q, false);
  }

  void PostLine(string q, bool shortcut)
  {
    // Shortcut commands have their own text. A user's draft and its local-only
    // routing must survive the action, even while a model becomes available.
    reactionText = q;
    chat.friend.Together(DateTime.Now);
    bool allowOnline = voiceTurn ? liveMayLink && route.Linked : !localDraft && !shortcut;
    StopPlayback();
    messages.Add(true, q);
    if (!shortcut && !voiceTurn)
      input.Clear();
    if (!voiceTurn)
      AfterClick();
    chat.friend.lastPlay = Companion.time.ElapsedMilliseconds;
    string answer = chat.Local(q);
    if (answer == null && !shortcut)
      answer = Suggest(q);
    if (shortcut && answer == null)
      answer = "这项互动暂时不可用。";
    if (answer != null)
    {
      if (proposed != null && (answer == "已经忘记这条了。" || answer.StartsWith("记住啦")))
        ShowNote(null);
      if (answer == "已经忘记这条了。")
      {
        messages.ClearFeed();
        route.ResetCloud();
        read.Checked = false;
      }

      bool readable = !answer.StartsWith("你让我记住了这些") && !answer.Contains("本机记忆") && !answer.StartsWith("我记得你说过") && !answer.StartsWith("你记下的约定");
      lastOrigin = "这句由小白在本机回答";
      Status(null);
      Finish(answer, readable);
      return;
    }

    route.RefreshHost();
    wasLinked = route.Linked;
    var req = route.Prepare(q, allowOnline);
    if (req.host == null && !req.local)
    {
      Status(route.CanRun ? "本机模型未找到，暂用简单模式" : null);
      Finish(req.fallback, true);
      return;
    }

    var cts = pending = new CancellationTokenSource();
    Busy(true);
    if (read.Checked || voiceTurn)
      speaker.Prepare();
    if (req.host != null)
      Status("小白正在想   ·   Codex，可以接着打字");
    else
    {
      sub.Text = "本机 · Qwen 2.5";
      Status("小白正在想   ·   本机处理，可以接着打字");
    }

    Task.Run(delegate
    {
      ChatAnswer reply = null;
      try
      {
        reply = route.Generate(req, cts.Token, model => Ui(delegate
        {
          if (pending == cts && !cts.IsCancellationRequested)
            sub.Text = "Codex · " + model;
        }), () => Ui(delegate
        {
          if (pending != cts || cts.IsCancellationRequested)
            return;
          sub.Text = req.local ? "本机 · Qwen 2.5" : "简单模式";
          Status("Codex 暂时不可用，转回本机…");
        }));
      }
      catch (OperationCanceledException)
      {
      }
      catch (Exception)
      {
      }

      Ui(delegate
      {
        if (pending != cts)
          return;
        pending = null;
        bool stopped = cts.IsCancellationRequested;
        cts.Dispose();
        Busy(false);
        route.RefreshHost();
        wasLinked = route.Linked;
        if (stopped)
        {
          Finish("好，先停在这里。", false);
          return;
        }

        if (reply == null || String.IsNullOrWhiteSpace(reply.text))
        {
          Status("模型暂时不可用，已用简单模式回答");
          Finish(req.fallback, false);
          return;
        }

        route.Accept(q, reply);
        wasLinked = route.Linked;
        if (!wasLinked && input.TextLength > 0)
          localDraft = true;
        lastOrigin = reply.kind == AnswerKind.Codex ? "本次回答来自 Codex · " + reply.model : reply.kind == AnswerKind.Local ? "本次回答来自本机 · Qwen 2.5" : "本次回答来自简单模式";
        Status(reply.kind == AnswerKind.Simple ? "模型暂时不可用，已用简单模式回答" : reply.dropped ? "Codex 暂时不可用，这句由本机 Qwen 回答" : reply.kind == AnswerKind.Local && route.Linked ? "这句由本机回答，下条自动使用 Codex" : null);
        Finish(reply.text, true);
      });
    });
  }

  void Finish(string answer, bool readable)
  {
    if (ended || IsDisposed || String.IsNullOrEmpty(answer))
      return;
    actor.React(reactionText, answer, Companion.time.ElapsedMilliseconds);
    messages.Add(false, answer, readable);
    RefreshHeader();
    if (voiceTurn)
    {
      voiceTurn = false;
      if (live.Active && live.stage == VoiceStage.Thinking)
      {
        if (readable)
        {
          live.Go(VoiceStage.Reading, ClockMs);
          Speak(answer, false);
        }
        else
          live.Go(VoiceStage.Quiet, ClockMs);
        PaintLive();
      }
    }
    else if (readable)
      ReadAloud(answer);
    if (answered != null)
      answered();
  }

  protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
  {
    if ((keyData & Keys.KeyCode) == Keys.Tab)
      keyboardNav = true;
    if (keyData == Keys.Escape && !input.Choosing)
    {
      Close();
      return true;
    }

    return base.ProcessCmdKey(ref msg, keyData);
  }

  protected override void Dispose(bool disposing)
  {
    bool release = disposing && !ended;
    if (release)
    {
      ended = true;
      StopPerformance();
      linkTimer.Dispose();
      help.Dispose();
      if (pending != null)
        pending.Cancel();
      DisposeVoice();
      chat.recent.Clear();
      route.ResetCloud();
    }

    base.Dispose(disposing);
    if (release)
    {
      if (avatar.Image != null)
        avatar.Image.Dispose();
      own.Dispose();
      label.Dispose();
      regular.Dispose();
      title.Dispose();
    }
  }
}

sealed partial class Gaze
{
  ChatWindow chatWindow;
  bool ChatOpen
  {
    get
    {
      return chatWindow != null && !chatWindow.IsDisposed && chatWindow.Visible && chatWindow.WindowState != FormWindowState.Minimized;
    }
  }

  bool InsideDialog
  {
    get
    {
      return ChatOpen || personalWindow != null && !personalWindow.IsDisposed && personalWindow.Visible;
    }
  }

  void ShowChat()
  {
    var t = Companion.target;
    if (paused || t == null || t.editing)
      return;
    trip.Stop();
    flight.active = false;
    life.Clear();
    card.Reset();
    CancelSpells();
    previewEnd = 0;
    jumpAt = -JumpDuration;
    speech.HideLine();
    lastAttention = Companion.time.ElapsedMilliseconds;
    if (chatWindow != null && !chatWindow.IsDisposed)
    {
      chatWindow.WindowState = FormWindowState.Normal;
      chatWindow.Activate();
      chatWindow.ResumeInput();
      return;
    }

    var chat = new Dialogue(life, new Memories(dataHome), new LocalBrain(AppDomain.CurrentDomain.BaseDirectory), delegate (Spell skill)
    {
      var actor = Companion.target;
      if (paused || actor == null || actor.editing || Urgent(actor))
        return false;
      StartSpell(skill);
      return dragon.spell == skill;
    });
    var window = chatWindow = new ChatWindow(chat, skin, t.dpi / 96f, t.bounds);
    window.answered = delegate
    {
      long now = Companion.time.ElapsedMilliseconds;
      lastAttention = now;
      life.lastPlay = now;
      var actor = Companion.target;
      if (actor != null && !paused && !IsDown && !dragging && !card.Active && !dragon.Active && !flight.active && actor.status == Mode.None && (!Activity.enabled || Activity.current == Mode.None) && !Urgent(actor))
        life.Play(life.Rank >= 1 ? Habit.Wave : Habit.Look, now, false);
    };
    window.FormClosed += delegate
    {
      if (chatWindow == window)
        chatWindow = null;
    };
    window.Show();
    window.Activate();
  }

  void CloseTalk()
  {
    var f = chatWindow;
    chatWindow = null;
    if (f != null && !f.IsDisposed)
    {
      f.Close();
      f.Dispose();
    }
  }
}
