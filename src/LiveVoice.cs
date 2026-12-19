using System;
using System.Drawing;
using System.Speech.Recognition;
using System.Text.RegularExpressions;
using System.Windows.Forms;
using Microsoft.Win32;

internal enum VoiceStage
{
  Off,
  Waiting,
  Listening,
  Thinking,
  Reading,
  Quiet
}

internal enum VoiceAction
{
  None,
  Wake,
  Cancel,
  Interrupt,
  Exit,
  Post
}

// All transitions including deadlines run on the form thread. The recognizer
// and the speech worker never write the composer or submit text themselves.
internal sealed class LiveFlow
{
  internal VoiceStage stage;
  internal const long Shutdown = 120000, Rest = 20000, Gap = 1120, Echo = 750;
  internal long last, changed, submitAt, activeUntil;
  internal bool Active
  {
    get
    {
      return stage != VoiceStage.Off;
    }
  }

  internal string words = "", partial = "";
  internal static readonly string[] starts =
  {
    "小白",
    "你好小白",
    "小白小白",
    "小白在吗",
    "小白听我说"
  };
  internal static readonly string[] controls =
  {
    "结束语聊",
    "退出语聊",
    "小白结束语聊",
    "小白停一下",
    "小白停下",
    "打断一下",
    "取消这句",
    "暂停听写"
  };
  internal static string Plain(string s)
  {
    return Regex.Replace(s ?? "", @"[\s，。？！、,?!．\.~～：:]", "");
  }

  // Only normalize a complete spoken command. Longer utterances such as
  // "不要结束语聊" must remain ordinary dictation, including their negation.
  internal static string CommandKey(string text)
  {
    string key = Plain(text);
    if (Regex.IsMatch(key, @"\A(?:小白)?(?:结[束术](?:语聊|与聊|雨聊|语音|语了|预聊|聊天|语料)|退出语聊)\z"))
      return "结束语聊";
    return key;
  }

  internal static bool Sensitive(string s)
  {
    return Regex.IsMatch(Plain(s), @"记住|忘记|忘掉|删[除掉]|清空|叫我|改名|购买|兑换|记忆|记得什么|记得我吗|我的约定|说过什么");
  }

  internal void Go(VoiceStage next, long now)
  {
    stage = next;
    words = partial = "";
    changed = now;
    submitAt = activeUntil = 0;
    if (next == VoiceStage.Off || next == VoiceStage.Listening)
      last = now;
  }

  internal void Start(long now)
  {
    Go(VoiceStage.Waiting, now);
    last = now;
  }

  internal void Detected(long now, string hypothesis)
  {
    if (stage != VoiceStage.Listening)
      return;
    activeUntil = now + 3000;
    if (!String.IsNullOrWhiteSpace(hypothesis))
      partial = LocalBrain.Clean(hypothesis, 70);
  }

  internal void Rejected(long now)
  {
    if (stage != VoiceStage.Listening)
      return;
    partial = "";
    activeUntil = 0;
    if (words.Length > 0)
      submitAt = now + Gap;
  }

  internal VoiceAction Result(string heard, float confidence, bool command, long now)
  {
    string key = CommandKey(heard);
    if (!Active || key.Length == 0)
      return VoiceAction.None;
    if (command && confidence >= .52f)
    {
      int c = Array.IndexOf(controls, key);
      if (c >= 0 && c < 3)
        return VoiceAction.Exit;
      if (c >= 3 && c < 6)
        return VoiceAction.Interrupt;
      if (c >= 6 && stage == VoiceStage.Listening)
        return VoiceAction.Cancel;
      if (stage == VoiceStage.Waiting && Array.IndexOf(starts, key) >= 0 && confidence >= .61f)
        return VoiceAction.Wake;
    }

    if (command || stage != VoiceStage.Listening)
      return VoiceAction.None;
    if (confidence < .29f)
    {
      Rejected(now);
      return VoiceAction.None;
    }

    activeUntil = 0;
    partial = "";
    if (key == "结束语聊")
      return VoiceAction.Exit;
    if (key == "取消这句" || key == "暂停听写")
      return VoiceAction.Cancel;
    string clean = LocalBrain.Clean(heard, 280);
    if (words.Length + clean.Length > 280)
      return VoiceAction.Cancel;
    words += clean;
    submitAt = now + Gap;
    last = now;
    return VoiceAction.None;
  }

  internal VoiceAction Tick(long now, bool busy, bool talking)
  {
    if (!Active)
      return VoiceAction.None;
    if (now - last >= Shutdown)
      return VoiceAction.Exit;
    if (stage == VoiceStage.Listening)
    {
      if (now < activeUntil)
        return VoiceAction.None;
      if (words.Length > 0 && now >= submitAt)
        return VoiceAction.Post;
      if (words.Length == 0 && now - last >= Rest)
        Go(VoiceStage.Waiting, now);
    }
    else if (stage == VoiceStage.Reading && !talking && !busy)
      Go(VoiceStage.Quiet, now);
    else if (stage == VoiceStage.Quiet && !talking && !busy && now - changed >= Echo)
    {
      Go(VoiceStage.Listening, now);
    }

    return VoiceAction.None;
  }
}

internal sealed partial class ChatWindow
{
  readonly LiveFlow live = new LiveFlow();
  readonly Timer liveTick = new Timer
  {
    Interval = 90
  };
  readonly Button liveButton = new Button();
  readonly Label liveTitle = new Label(), liveNote = new Label();
  SpeechRecognitionEngine liveEngine;
  bool liveMayLink, voiceTurn, watchSession;
  int requestedGrammar = -1;
  volatile int currentGrammar = -1;
  long ClockMs
  {
    get
    {
      return Companion.time.ElapsedMilliseconds;
    }
  }

  void AttachLive()
  {
    Style(liveButton, "语聊");
    Put(liveButton, 174, 6, 68, 26);
    help.SetToolTip(liveButton, "连续语音。只有选定开始方式之后才会打开麦克风。");
    liveTitle.Font = liveNote.Font = label;
    liveTitle.ForeColor = Color.FromArgb(158, 47, 85);
    liveNote.ForeColor = ink;
    liveTitle.BackColor = liveNote.BackColor = Color.FromArgb(255, 243, 247);
    liveTitle.TextAlign = liveNote.TextAlign = ContentAlignment.MiddleLeft;
    liveNote.AutoEllipsis = true;
    liveTitle.AutoEllipsis = true;
    liveTitle.Visible = liveNote.Visible = false;
    Put(liveTitle, 12, 63, 362, 23);
    Put(liveNote, 12, 86, 362, 24);
    liveButton.Click += delegate
    {
      if (live.Active)
        StopLive("已结束语聊，麦克风已关。");
      else if (!busy && recognizer == null)
        ChooseLive();
    };
    liveTick.Tick += delegate
    {
      if (ended || !live.Active)
        return;
      if (WindowState == FormWindowState.Minimized || !Visible)
      {
        StopLive("已收起聊天，麦克风已关。");
        return;
      }

      if (ear != null && loadingEar != 0 && ClockMs >= loadingEar)
      {
        StopLive("识别准备时间过长，麦克风已关。");
        return;
      }

      var action = live.Tick(ClockMs, busy, speaker.Playing);
      if (action == VoiceAction.Exit)
      {
        StopLive("两分钟没有说话，麦克风已关。");
        return;
      }

      LiveAct(action);
      PaintLive();
    };
    Resize += delegate
    {
      if (live.Active && WindowState == FormWindowState.Minimized)
        StopLive("已最小化，麦克风已关。");
    };
    VisibleChanged += delegate
    {
      if (live.Active && !Visible)
        StopLive("麦克风已关。");
    };
    mic.Click += delegate
    {
      if (!live.Active)
        return;
      if (live.stage == VoiceStage.Waiting)
        LiveAct(VoiceAction.Wake);
      else if (live.stage == VoiceStage.Listening)
        LiveAct(VoiceAction.Cancel);
      else
        LiveAct(VoiceAction.Interrupt);
    };
  }

  void ChooseLive()
  {
    var menu = new ContextMenuStrip
    {
      Font = Font
    };
    menu.Items.Add("开始语聊 · 只用本机", null, delegate
    {
      StartLive(false);
    });
    if (route.Linked)
      menu.Items.Add("开始语聊 · 允许文字发往 Codex（使用额度）", null, delegate
      {
        StartLive(true);
      });
    menu.Items.Add(new ToolStripSeparator());
    foreach (string line in new[]
    {
      "开启麦克风后，先叫「小白」或「你好小白」",
      "亮起倾听提示后说话，停顿后自动发送并朗读",
      "说「小白停一下」打断，「结束语聊」关闭",
      "本机识别，2 分钟无对话或最小化就关闭"
    }

    )
      menu.Items.Add(new ToolStripLabel(line) { ForeColor = muted });
    MenuPopup(menu, liveButton);
  }

  void SessionChanged(object sender, SessionSwitchEventArgs e)
  {
    if (e.Reason == SessionSwitchReason.SessionLock || e.Reason == SessionSwitchReason.ConsoleDisconnect || e.Reason == SessionSwitchReason.RemoteDisconnect)
      Ui(delegate
      {
        if (live.Active)
          StopLive("会话已锁定，麦克风已关。");
      });
  }

  void PowerChanged(object sender, PowerModeChangedEventArgs e)
  {
    if (e.Mode == PowerModes.Suspend)
      Ui(delegate
      {
        if (live.Active)
          StopLive("系统休眠，麦克风已关。");
      });
  }

  internal static Grammar SpeechChoices(RecognizerInfo info, string name, string[] words)
  {
    var builder = new GrammarBuilder
    {
      Culture = info.Culture
    };
    builder.Append(new Choices(words));
    return new Grammar(builder)
    {
      Name = name
    };
  }

  void StartLive(bool allowOnline)
  {
    if (ended || busy || live.Active || recognizer != null || WindowState == FormWindowState.Minimized || !Visible)
      return;
    string folder = HearingLink.Folder(chat.model.Root);
    if (attachAudio == null && HearingLink.Present(folder))
    {
      StartEar(folder, allowOnline, false);
      return;
    }

    var info = Recognizer();
    if (info == null)
    {
      Status("缺少简体中文语音识别，麦克风未开启。");
      return;
    }

    if (allowOnline && !route.Linked)
    {
      Status("Codex 已断开，可选择只用本机。");
      return;
    }

    StopPlayback();
    try
    {
      var engine = liveEngine = new SpeechRecognitionEngine(info);
      var wake = SpeechChoices(info, "wake", LiveFlow.starts);
      var controls = SpeechChoices(info, "control", LiveFlow.controls);
      var dictation = new DictationGrammar
      {
        Name = "speech",
        Enabled = false
      };
      engine.LoadGrammar(wake);
      engine.LoadGrammar(controls);
      engine.LoadGrammar(dictation);
      engine.EndSilenceTimeout = TimeSpan.FromMilliseconds(490);
      engine.EndSilenceTimeoutAmbiguous = TimeSpan.FromMilliseconds(740);
      engine.InitialSilenceTimeout = TimeSpan.Zero;
      engine.BabbleTimeout = TimeSpan.FromSeconds(10);
      currentGrammar = requestedGrammar = 0;
      engine.RecognizerUpdateReached += delegate (object o, RecognizerUpdateReachedEventArgs e)
      {
        if (engine != liveEngine || !(e.UserToken is int))
          return;
        int next = (int)e.UserToken;
        try
        {
          wake.Enabled = next == 0;
          dictation.Enabled = next == 1;
          currentGrammar = next;
          Ui(delegate
          {
            if (engine == liveEngine)
              PaintLive();
          });
        }
        catch (Exception)
        {
          Ui(delegate
          {
            if (engine == liveEngine)
              StopLive("语音识别暂时不可用，麦克风已关。");
          });
        }
      };
      engine.SpeechDetected += delegate
      {
        if (currentGrammar == 1)
          Ui(delegate
          {
            if (engine == liveEngine)
              live.Detected(ClockMs, "");
          });
      };
      engine.SpeechHypothesized += delegate (object o, SpeechHypothesizedEventArgs e)
      {
        if (currentGrammar != 1 || e.Result == null)
          return;
        string words = e.Result.Text;
        Ui(delegate
        {
          if (engine == liveEngine)
            live.Detected(ClockMs, words);
        });
      };
      engine.SpeechRecognitionRejected += delegate
      {
        Ui(delegate
        {
          if (engine == liveEngine)
            live.Rejected(ClockMs);
        });
      };
      engine.SpeechRecognized += delegate (object o, SpeechRecognizedEventArgs e)
      {
        var r = e.Result;
        if (r == null)
          return;
        string text = r.Text;
        float confidence = r.Confidence;
        bool command = r.Grammar != dictation;
        int mode = currentGrammar;
        Ui(delegate
        {
          if (engine != liveEngine || (!command && (mode != 1 || requestedGrammar != 1)))
            return;
          LiveResult(text, confidence, command);
        });
      };
      engine.RecognizeCompleted += delegate
      {
        Ui(delegate
        {
          if (engine == liveEngine)
            StopLive("音频输入已停止，麦克风已关。");
        });
      };
      ConnectInput(engine);
      live.Start(ClockMs);
      liveMayLink = allowOnline;
      engine.RecognizeAsync(RecognizeMode.Multiple);
      WatchLive();
    }
    catch (Exception)
    {
      StopLive("无法开启语聊，请检查中文语音包及麦克风权限。");
    }
  }

  void WatchLive()
  {
    watchSession = true;
    SystemEvents.SessionSwitch += SessionChanged;
    SystemEvents.PowerModeChanged += PowerChanged;
    liveTick.Start();
    speaker.Prepare();
    LiveControls();
    PaintLive();
    Status(null);
  }

  void LiveResult(string words, float level, bool command)
  {
    if (!live.Active)
      return;
    LiveAct(live.Result(words, level, command, ClockMs));
    PaintLive();
  }

  void LiveAct(VoiceAction action)
  {
    if (!live.Active || ended)
      return;
    switch (action)
    {
      case VoiceAction.None:
        return;
      case VoiceAction.Wake:
        live.Go(VoiceStage.Listening, ClockMs);
        break;
      case VoiceAction.Cancel:
        live.Go(VoiceStage.Waiting, ClockMs);
        Status("这句没有发送。叫「小白」继续。");
        break;
      case VoiceAction.Interrupt:
        if (pending != null && voiceTurn)
          pending.Cancel();
        StopPlayback();
        live.last = ClockMs;
        live.Go(VoiceStage.Quiet, ClockMs);
        Status("停下来啦，轮到你说了。");
        break;
      case VoiceAction.Exit:
        StopLive("语聊已结束，麦克风已关。");
        return;
      case VoiceAction.Post:
        string q = LocalBrain.Clean(live.words, 280);
        if (q.Length == 0 || busy)
          return;
        if (LiveFlow.Sensitive(q))
        {
          live.Go(VoiceStage.Waiting, ClockMs);
          messages.Add(false, "为保护你的记忆和称呼，这句话没有发送。请用文字确认，或再叫我继续聊。", false);
          break;
        }

        live.Go(VoiceStage.Thinking, ClockMs);
        voiceTurn = true;
        PaintLive();
        PostLine(q, false);
        break;
    }

    PaintLive();
  }

  void LiveControls()
  {
    bool on = live.Active;
    liveTitle.Visible = liveNote.Visible = on;
    LayoutFeed();
    liveButton.Text = on ? "结束语聊" : "语聊";
    liveButton.ForeColor = on ? Color.FromArgb(165, 43, 78) : violet;
    liveButton.BackColor = on ? Color.FromArgb(255, 223, 233) : light;
    liveButton.Enabled = on || (!busy && recognizer == null);
    nature.Enabled = read.Enabled = tone.Enabled = book.Enabled = modeSwitch.Enabled = !on && !busy && recognizer == null;
    EnableQuick(!on && !busy && recognizer == null);
    mic.Enabled = on || !busy;
    if (on)
    {
      modeSwitch.Text = liveMayLink ? "跟随模式" : "只用本机";
      help.SetToolTip(liveButton, "立即结束这次语聊并关闭麦克风");
    }
    else
    {
      mic.Text = "按住说话";
      mic.BackColor = light;
      help.SetToolTip(liveButton, "连续语音。选定开始方式后开启麦克风。");
    }

    help.SetToolTip(mic, on ? "点这里唤醒、取消这句，或打断小白的朗读" : "按住说话，松开后核对，再发送");
    RefreshHeader();
  }

  void LayoutFeed()
  {
    int y = live.Active ? 115 : 66;
    int bottom = proposed == null ? 285 : 243;
    messages.SetBounds(0, (int)Math.Round(y * z), (int)Math.Round(386 * z), (int)Math.Round((bottom - y) * z));
  }

  void PaintLive()
  {
    if (ended || !live.Active || liveEngine == null && ear == null)
      return;
    bool waiting = live.stage == VoiceStage.Waiting, listening = live.stage == VoiceStage.Listening;
    int next = waiting ? 0 : listening ? 1 : live.stage == VoiceStage.Quiet ? 3 : 2;
    if (requestedGrammar != next)
    {
      requestedGrammar = next;
      try
      {
        if (ear != null)
        {
          ear.Stage(next);
          if (loadingEar == 0)
            loadingEar = ClockMs + 6000;
        }
        else
          liveEngine.RequestRecognizerUpdate(next);
      }
      catch (Exception)
      {
        StopLive("语音模式切换失败，麦克风已关。");
        return;
      }
    }

    actor.Hear(listening && currentGrammar == 1, ClockMs);
    string routeText = liveMayLink ? (wasLinked ? "文字发往 Codex" : "本机回答 · Codex 恢复后自动切换") : "只用本机";
    liveTitle.Text = (ear != null && currentGrammar < 0 ? "   ◌ 正在准备语音   ·   " : "   ● 麦克风已开   ·   ") + routeText;
    liveNote.Text = "   " + (ear != null && currentGrammar < 0 ? "语音就绪后再说话，可随时点「结束语聊」。" : waiting ? "叫「小白」「你好小白」，或点下方「现在说」" : listening ? (currentGrammar != 1 ? "我在呢，马上就好…" : live.words + live.partial == "" ? "我在听，停顿后发送。说「结束语聊」关闭。" : ((live.partial == "" ? "即将发送  " : "听到  ") + live.words + live.partial)) : live.stage == VoiceStage.Thinking ? "正在想…  说「小白停一下」可打断" : live.stage == VoiceStage.Reading ? "正在朗读…  说「小白停一下」可打断" : "我在呢，马上轮到你说…");
    mic.Text = waiting ? "现在说" : listening ? "取消这句" : "打断";
    mic.BackColor = listening ? Color.FromArgb(255, 222, 233) : light;
  }

  void StopLive(string message)
  {
    if (!live.Active && liveEngine == null && ear == null)
      return;
    var prior = ear;
    ear = null;
    loadingEar = 0;
    if (prior != null)
      prior.Dispose();
    var engine = liveEngine;
    liveEngine = null;
    liveTick.Stop();
    live.Go(VoiceStage.Off, ClockMs);
    liveMayLink = false;
    requestedGrammar = currentGrammar = -1;
    actor.Hear(false, ClockMs);
    if (voiceTurn && pending != null)
      pending.Cancel();
    voiceTurn = false;
    StopPlayback();
    if (watchSession)
    {
      watchSession = false;
      try
      {
        SystemEvents.SessionSwitch -= SessionChanged;
        SystemEvents.PowerModeChanged -= PowerChanged;
      }
      catch (Exception)
      {
      }
    }

    if (engine != null)
    {
      try
      {
        engine.RecognizeAsyncCancel();
      }
      catch (Exception)
      {
      }

      try
      {
        engine.SetInputToNull();
      }
      catch (Exception)
      {
      }

      try
      {
        engine.Dispose();
      }
      catch (Exception)
      {
      }
    }

    if (!ended)
    {
      LiveControls();
      Status(message);
    }
  }
}
