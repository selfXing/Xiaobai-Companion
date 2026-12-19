using System;
using System.Runtime.InteropServices;
using System.Windows.Forms;

// Keyboard focus belongs to the user's editor or a real dialog. Setting
// Form.TopMost at handle creation activated the decorative forms on Windows.
// Use a nonactivating topmost window and normal WinForms visibility instead.
internal abstract class PassiveSurface : Form
{
  [DllImport("user32.dll", EntryPoint = "SetWindowPos")]
  static extern bool StackWindow(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
  const uint NoResize = 1, NoMove = 2, NoActivate = 16, NoOwnerZOrder = 512;
  protected PassiveSurface()
  {
    SetStyle(ControlStyles.Selectable, false);
    ShowInTaskbar = false;
    TabStop = false;
  }

  protected override CreateParams CreateParams
  {
    get
    {
      var p = base.CreateParams;
      p.ExStyle |= 0x08000088;
      return p;
    }
  }

  protected override bool ShowWithoutActivation
  {
    get
    {
      return true;
    }
  }

  protected override void OnVisibleChanged(EventArgs e)
  {
    base.OnVisibleChanged(e);
    if (Visible && IsHandleCreated && !Disposing)
      StackWindow(Handle, (IntPtr)(-1), 0, 0, 0, 0, NoResize | NoMove | NoActivate | NoOwnerZOrder);
  }

  protected override void WndProc(ref Message m)
  {
    if (m.Msg == 0x21)
    {
      m.Result = (IntPtr)3;
      return;
    }

    base.WndProc(ref m);
  }
}
