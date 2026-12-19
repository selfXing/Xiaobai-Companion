using System;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;

// Focus is scoped to a single, explicitly opened message window. Never set
// the global foreground window or continuously refocus from a polling loop.
internal sealed partial class ChatWindow
{
  [DllImport("user32.dll")]
  static extern IntPtr GetForegroundWindow();
  [DllImport("user32.dll")]
  static extern IntPtr GetActiveWindow();
  [DllImport("user32.dll")]
  static extern IntPtr GetCapture();
  bool keyboardNav, queued, choosingMenu, insideBook;
  bool MayFocus()
  {
    IntPtr foreground = GetForegroundWindow();
    return !ended && !IsDisposed && IsHandleCreated && Visible && Enabled && WindowState != FormWindowState.Minimized && !choosingMenu && !insideBook && recognizer == null && GetCapture() == IntPtr.Zero && GetActiveWindow() == Handle && (foreground == Handle || foreground == IntPtr.Zero && ContainsFocus);
  }

  internal void ResumeInput()
  {
    keyboardNav = false;
    if (MayFocus() && !input.Focused && input.CanFocus && !input.Composing)
    {
      ActiveControl = input;
      input.Focus();
    }
  }

  void AfterClick()
  {
    keyboardNav = false;
    if (queued || ended)
      return;
    queued = true;
    Ui(delegate
    {
      queued = false;
      if (!keyboardNav)
        ResumeInput();
    });
  }

  void InstallFocus()
  {
    ActiveControl = input;
    KeyPreview = true;
    foreach (Control control in Controls)
    {
      var c = control;
      c.MouseDown += delegate
      {
        keyboardNav = false;
      };
      if (c != input)
      {
        c.MouseUp += delegate (object s, MouseEventArgs e)
        {
          if (e.Button == MouseButtons.Left && recognizer == null)
            AfterClick();
        };
        if (c is Button || c is CheckBox)
          c.Click += delegate
          {
            if (!choosingMenu && !insideBook && recognizer == null)
              AfterClick();
          };
      }
    }

    input.GotFocus += delegate
    {
      keyboardNav = false;
      Invalidate();
    };
    // Losing focus is part of a normal press. Refocusing here cancels the
    // button's capture before MouseUp and silently suppresses Click. Return
    // to the edit control only after release, menu close, or reactivation.
    input.LostFocus += delegate
    {
      if (!ended)
        Invalidate();
    };
    Shown += delegate
    {
      ResumeInput();
    };
    Activated += delegate
    {
      if (!keyboardNav && !insideBook)
        AfterClick();
    };
    MouseUp += delegate (object s, MouseEventArgs e)
    {
      if (e.Button == MouseButtons.Left)
        AfterClick();
    };
  // When an incidental click left a button selected, the first printable
  // key (including a pinyin initial) belongs to the composer.
  }

  protected override bool ProcessKeyPreview(ref Message m)
  {
    if (m.Msg == 0x100 && !input.Focused && !keyboardNav && MayFocus())
    {
      int key = m.WParam.ToInt32();
      if ((ModifierKeys & (Keys.Alt | Keys.Control)) == 0 && ((key >= 48 && key <= 90) || (key >= 96 && key <= 111) || key >= 186 && key <= 226 || key == 229))
        ResumeInput();
    }

    return base.ProcessKeyPreview(ref m);
  }

  void MenuPopup(ContextMenuStrip menu, Control target)
  {
    PopupAt(menu, target, new Point(0, target.Height + 2));
  }

  void PopupAt(ContextMenuStrip menu, Control target, Point point)
  {
    choosingMenu = true;
    menu.ShowImageMargin = false;
    menu.Closed += delegate
    {
      choosingMenu = false;
      AfterClick();
      Ui(delegate
      {
        menu.Dispose();
      });
    };
    try
    {
      menu.Show(target, point);
    }
    catch
    {
      choosingMenu = false;
      menu.Dispose();
      AfterClick();
    }
  }
}
