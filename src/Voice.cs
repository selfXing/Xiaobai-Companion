using System;
using System.Drawing;
using System.Speech.Recognition;
using System.Text;
using System.Windows.Forms;

internal sealed partial class ChatWindow
{
  VoiceLink speaker;
  int voiceID;
  SpeechRecognitionEngine recognizer;
  internal Action<SpeechRecognitionEngine> attachAudio = null;
  void ConnectInput(SpeechRecognitionEngine engine)
  {
    if (attachAudio != null)
      attachAudio(engine);
    else
      engine.SetInputToDefaultAudioDevice();
  }

  readonly Timer timeout = new Timer
  {
    Interval = 15000
  };
  readonly StringBuilder dictated = new StringBuilder();
  bool finishing;
  internal static RecognizerInfo Recognizer()
  {
    foreach (var i in SpeechRecognitionEngine.InstalledRecognizers())
      if (i.Culture.Name == "zh-CN")
        return i;
    return null;
  }

  void VoiceMenu()
  {
    if (ended || recognizer != null)
      return;
    var menu = new ContextMenuStrip
    {
      Font = Font,
      ShowCheckMargin = true
    };
    foreach (int i in VoiceLink.order)
    {
      int choice = i;
      var item = new ToolStripMenuItem(VoiceLink.names[i])
      {
        Checked = choice == voiceID
      };
      item.Click += delegate
      {
        StopPlayback();
        voiceID = choice;
        chat.friend.save.Set("voice", voiceID);
        chat.friend.save.Flush(true);
        Status("已选「" + VoiceLink.names[voiceID] + "」   ·   " + (read.Checked ? "回复时自动朗读" : "勾选朗读后，小白会念出新回复"));
        ToneLabel();
      };
      menu.Items.Add(item);
    }

    menu.Items.Add(new ToolStripSeparator());
    menu.Items.Add("试听当前声线", null, delegate
    {
      Speak(VoiceLink.Sample, true);
    });
    if (speaker.Playing)
      menu.Items.Add("停止播放", null, delegate
      {
        StopPlayback();
        Status(null);
      });
    MenuPopup(menu, tone);
  }

  void ToneLabel()
  {
    help.SetToolTip(tone, "当前声线「" + VoiceLink.names[voiceID] + "」\n点击试听或切换声音");
  }

  void AttachVoice()
  {
    speaker = new VoiceLink(chat.model.Root);
    voiceID = chat.friend.save.Num("voice", VoiceLink.DefaultVoice, 0, VoiceLink.names.Length - 1);
    ToneLabel();
    tone.Click += delegate
    {
      VoiceMenu();
    };
    messages.replay = s => Speak(s, true);
    messages.showMenu = (menu, point) => PopupAt(menu, messages, point);
    read.CheckedChanged += delegate
    {
      if (ended)
        return;
      if (!read.Checked)
      {
        StopPlayback();
        Status("已关闭朗读");
      }
      else if (!speaker.Available)
      {
        read.Checked = false;
        Status("找不到「伙伴对话」中的语音包");
      }
      else
        Status("本次聊天自动朗读   ·   " + VoiceLink.names[voiceID] + "，本机合成");
    };
    mic.MouseDown += delegate (object sender, MouseEventArgs e)
    {
      if (e.Button == MouseButtons.Left)
        Listen();
    };
    mic.MouseUp += delegate (object sender, MouseEventArgs e)
    {
      if (e.Button == MouseButtons.Left)
        ReleaseMic();
    };
    mic.MouseCaptureChanged += delegate
    {
      if (!mic.Capture)
        ReleaseMic();
    };
    mic.KeyDown += delegate (object sender, KeyEventArgs e)
    {
      if (e.KeyCode == Keys.Space)
      {
        e.SuppressKeyPress = true;
        Listen();
      }
    };
    mic.KeyUp += delegate (object sender, KeyEventArgs e)
    {
      if (e.KeyCode == Keys.Space)
        ReleaseMic();
    };
    mic.LostFocus += delegate
    {
      ReleaseMic();
    };
    Deactivate += delegate
    {
      ReleaseMic();
    };
    timeout.Tick += delegate
    {
      if (finishing)
      {
        CloseMic();
        Status("识别已停止，可以直接打字");
      }
      else
        ReleaseMic();
    };
  }

  void Speak(string text, bool preview)
  {
    if (ended || recognizer != null || String.IsNullOrWhiteSpace(text) || preview && live.Active)
      return;
    if (!speaker.Available)
    {
      Status("找不到「伙伴对话」中的语音包");
      return;
    }

    if (preview)
      Status("正在朗读「" + VoiceLink.names[voiceID] + "」   ·   在声线菜单里可停止");
    if (preview)
      actor.React("", text, Companion.time.ElapsedMilliseconds);
    speaker.Say(text, voiceID, ok => Ui(delegate
    {
      if (!ok)
      {
        read.Checked = false;
        Status("朗读暂不可用，请检查语音包和输出设备");
      }
      else if (preview && !busy && recognizer == null)
        Status(null);
    }));
  }

  void ReadAloud(string s)
  {
    if (read.Checked)
      Speak(s, false);
  }

  void StopPlayback()
  {
    if (speaker != null)
      speaker.Stop();
  }

  void Ui(Action action)
  {
    if (ended || IsDisposed || !IsHandleCreated)
      return;
    try
    {
      BeginInvoke((Action)delegate
      {
        if (!ended && !IsDisposed)
          action();
      });
    }
    catch (InvalidOperationException)
    {
    }
  }

  void Listen()
  {
    if (ended || busy || recognizer != null || live.Active)
      return;
    try
    {
      StopPlayback();
      var metadata = Recognizer();
      if (metadata == null)
      {
        Status("系统未安装简体中文语音识别");
        return;
      }

      dictated.Clear();
      finishing = false;
      var current = recognizer = new SpeechRecognitionEngine(metadata);
      current.LoadGrammar(new DictationGrammar());
      current.SpeechRecognized += delegate (object o, SpeechRecognizedEventArgs e)
      {
        if (e.Result == null || e.Result.Confidence < .17)
          return;
        string s = e.Result.Text;
        Ui(delegate
        {
          if (recognizer == current)
            dictated.Append(s);
        });
      };
      current.RecognizeCompleted += delegate (object o, RecognizeCompletedEventArgs e)
      {
        Ui(delegate
        {
          if (recognizer != current)
            return;
          string text = dictated.ToString().Trim();
          CloseMic();
          if (text.Length > 0)
          {
            int spare = input.MaxLength - input.TextLength + input.SelectionLength;
            if (spare > 0 && !input.Composing)
              input.SelectedText = LocalBrain.Clean(text, spare);
            else
            {
              Status("先完成选词或腾出输入空间，再按住说话");
              AfterClick();
              return;
            }

            Status("核对文字后再发送");
          }
          else
            Status("没听清，再按住试试");
          AfterClick();
        });
      };
      ConnectInput(current);
      current.RecognizeAsync(RecognizeMode.Multiple);
      actor.Hear(true, Companion.time.ElapsedMilliseconds);
      timeout.Interval = 15000;
      timeout.Start();
      mic.Text = "松开结束";
      mic.BackColor = Color.FromArgb(255, 222, 233);
      EnableQuick(false);
      nature.Enabled = liveButton.Enabled = send.Enabled = book.Enabled = tone.Enabled = modeSwitch.Enabled = false;
      Status("正在听   ·   最长 15 秒，松开后核对");
    }
    catch (Exception)
    {
      CloseMic();
      Status("无法启用语音，请检查麦克风和中文语言包");
    }
  }

  void ReleaseMic()
  {
    if (recognizer == null || finishing || ended)
      return;
    finishing = true;
    timeout.Stop();
    timeout.Interval = 2800;
    timeout.Start();
    Status("正在本机识别…");
    try
    {
      recognizer.RecognizeAsyncStop();
    }
    catch (Exception)
    {
      CloseMic();
      Status("录音已停止");
    }
  }

  void CloseMic()
  {
    actor.Hear(false, Companion.time.ElapsedMilliseconds);
    timeout.Stop();
    var r = recognizer;
    recognizer = null;
    finishing = false;
    if (r != null)
    {
      try
      {
        r.RecognizeAsyncCancel();
      }
      catch (Exception)
      {
      }

      try
      {
        r.SetInputToNull();
      }
      catch (Exception)
      {
      }

      try
      {
        r.Dispose();
      }
      catch (Exception)
      {
      }
    }

    dictated.Clear();
    if (!ended)
    {
      mic.Text = "按住说话";
      mic.BackColor = light;
      EnableQuick(!busy);
      nature.Enabled = liveButton.Enabled = send.Enabled = tone.Enabled = true;
      book.Enabled = modeSwitch.Enabled = !busy;
      AfterClick();
    }
  }

  void DisposeVoice()
  {
    StopLive(null);
    liveTick.Dispose();
    CloseMic();
    timeout.Dispose();
    if (speaker != null)
      speaker.Dispose();
  }
}
