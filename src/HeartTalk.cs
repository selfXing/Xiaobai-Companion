using System;
using System.Drawing;
using System.Windows.Forms;
using System.Globalization;

internal sealed partial class ChatWindow
{
  readonly Button nature = new Button(), acceptNote = new Button(), skipNote = new Button();
  readonly Label offerNote = new Label();
  HeartNote proposed;
  DateTime nextVisitCheck = DateTime.MinValue;
  void AttachHeart()
  {
    Style(nature, "性格");
    Put(nature, 117, 6, 50, 26);
    nature.Click += delegate
    {
      if (!busy && recognizer == null && !live.Active)
        ChooseNature();
    };
    help.SetToolTip(nature, "切换小白的性格，管理时段偏好和约定问候");
    offerNote.Font = label;
    offerNote.ForeColor = ink;
    offerNote.AutoEllipsis = true;
    offerNote.TextAlign = ContentAlignment.MiddleLeft;
    Put(offerNote, 13, 247, 226, 36);
    Style(acceptNote, "记住", true);
    Put(acceptNote, 242, 249, 62, 31);
    Style(skipNote, "不用");
    Put(skipNote, 311, 249, 61, 31);
    offerNote.Visible = acceptNote.Visible = skipNote.Visible = false;
    acceptNote.Click += delegate
    {
      if (proposed == null)
        return;
      if (!chat.friend.save.Yes("askNotes") || proposed.topic != "" && !chat.friend.save.Yes("checkIn"))
      {
        ShowNote(null);
        Status("记忆建议已关闭，这条没有保存。");
        return;
      }

      var v = proposed;
      if (v.Exists(chat.memory) || chat.memory.Remember(v.Saved))
      {
        string text = v.topic != "" && chat.friend.save.Yes("checkIn") ? "记住啦，到时我会在这里问候你。" : "已经记在这台电脑上啦。";
        messages.Add(false, text, false);
        ShowNote(null);
        Status(null);
      }
      else
        Status(chat.memory.notes.Count >= 20 ? "记忆已满，点「记忆」整理一下吧。" : "保存失败，请检查本机存储。");
    };
    skipNote.Click += delegate
    {
      ShowNote(null);
      Status("这条没有保存。");
    };
    Shown += delegate
    {
      VisitToday();
    };
  }

  void CheckOption(ContextMenuStrip menu, string key, string name)
  {
    var item = new ToolStripMenuItem(name)
    {
      Checked = chat.friend.save.Yes(key)
    };
    item.Click += delegate
    {
      bool enable = !chat.friend.save.Yes(key);
      chat.friend.save.Set(key, enable);
      chat.friend.save.Flush(true);
      if (key == "askNotes" || key == "checkIn")
        ShowNote(null);
      Status((enable ? "已开启" : "已关闭") + "  ·  " + name);
    };
    menu.Items.Add(item);
  }

  void ChooseNature()
  {
    var menu = new ContextMenuStrip
    {
      Font = Font,
      ShowCheckMargin = true
    };
    for (int i = 0; i < 4; i++)
    {
      int k = i;
      var item = new ToolStripMenuItem(Character.personalities[k] + "   ·   " + new[] { "软软地陪你", "嘴硬心软", "耐心倾听", "爱开小玩笑" }[k])
      {
        Checked = chat.friend.Nature == k
      };
      item.Click += delegate
      {
        chat.friend.SetNature(k);
        route.ResetCloud();
        chat.recent.Clear();
        RefreshHeader();
        string s = chat.friend.Welcome;
        messages.Add(false, s, true);
        actor.React("", s, ClockMs);
        Status("已切换为「" + Character.personalities[k] + "」。");
      };
      menu.Items.Add(item);
    }

    menu.Items.Add(new ToolStripSeparator());
    CheckOption(menu, "askNotes", "建议记住偏好和约定");
    CheckOption(menu, "checkIn", "到约定当天主动问候");
    CheckOption(menu, "learnBands", "统计和小白互动的时段");
    menu.Items.Add(new ToolStripLabel(chat.friend.Rhythm) { ForeColor = muted });
    menu.Items.Add("清除互动时段统计…", null, delegate
    {
      insideBook = true;
      try
      {
        if (MessageBox.Show(this, "清除和小白互动的时段统计？聊天记忆和好感会保留。", "小白 · 互动时段", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
        {
          chat.friend.ForgetBands();
          Status("已清除互动时段统计。");
        }
      }
      finally
      {
        insideBook = false;
        AfterClick();
      }
    });
    MenuPopup(menu, nature);
  }

  void ShowNote(HeartNote note)
  {
    proposed = note;
    bool show = note != null;
    offerNote.Text = show ? note.Question : "";
    help.SetToolTip(offerNote, show ? note.Saved + " \n点「记住」后才会保存，可在「记忆」里删除。" : "");
    offerNote.Visible = acceptNote.Visible = skipNote.Visible = show;
    LayoutFeed();
  }

  string Suggest(string q)
  {
    var c = chat.friend;
    if (!c.save.Yes("askNotes") || chat.memory.unavailable)
      return null;
    var note = HeartNote.Detect(q, DateTime.Today);
    if (note == null || note.topic != "" && !c.save.Yes("checkIn"))
      return null;
    bool known = note.Exists(chat.memory);
    if (!known && chat.memory.notes.Count < 20)
      ShowNote(note);
    if (note.topic != "")
      return note.LocalReply(c);
    if (known)
      return "嗯，我还记着你说过这件事。";
    if (chat.memory.notes.Count >= 20)
      return "记忆已经满了，这条没有保存。想整理一下的话，点「记忆」就好。";
    return new[]
    {
      "听到啦，想让我记住的话就点一下「记住」。",
      "这件事要不要留下来，由你决定哦。",
      "谢谢你告诉我。需要的话，我可以记下来。",
      "又知道了一点关于你的事。要放进记忆里吗？"
    }[c.Nature];
  }

  void VisitToday()
  {
    if (ended || busy || insideBook || choosingMenu || !Visible || WindowState == FormWindowState.Minimized || live.Active || recognizer != null || input.TextLength > 0 || DateTime.Now < nextVisitCheck)
      return;
    nextVisitCheck = DateTime.Now.AddMinutes(5);
    string greeting = HeartNote.Visit(chat.memory, DateTime.Now, chat.friend);
    if (greeting == "")
      return;
    messages.Add(false, greeting, false);
    actor.React("", greeting, ClockMs);
  }
}

sealed partial class Gaze
{
  long nextHeartCheck = 32000;
  bool OfferCheckIn(long now)
  {
    if (now < nextHeartCheck || !talk || !profile.Yes("checkIn") || now < life.nextLine || !Quiet.Available())
      return false;
    nextHeartCheck = now + 180000;
    string day = DateTime.Today.ToString("yyyyMMdd", CultureInfo.InvariantCulture);
    if (profile.Get("offeredOn") == day)
      return false;
    var notes = new Memories(dataHome);
    if (HeartNote.Due(notes, DateTime.Now) < 0)
      return false;
    // Only a neutral invitation appears outside the private chat. A reminder
    // is consumed when the chat shows it. Never include the event in TTS.
    profile.Set("offeredOn", day);
    profile.Flush(true);
    life.Play(Habit.Ask, now, false, "我记着你的小约定，想聊聊吗？");
    return true;
  }
}
