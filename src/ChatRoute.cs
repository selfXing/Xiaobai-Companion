using System;
using System.IO;
using System.Threading;
using System.Collections.Generic;

internal enum ChatPath
{
  Automatic,
  Local,
  Simple
}

internal enum AnswerKind
{
  Codex,
  Local,
  Simple
}

internal sealed class OnlineHost
{
  internal readonly Func<bool> open;
  internal readonly string program;
  internal OnlineHost(string exe, Func<bool> available)
  {
    program = exe;
    open = available;
  }

  internal static OnlineHost Current()
  {
    var desktop = DesktopCodex.Locate();
    return desktop == null ? null : new OnlineHost(desktop.exe, desktop.Open);
  }
}

internal sealed class ChatAnswer
{
  internal AnswerKind kind;
  internal string text, model;
  internal bool dropped;
}

internal sealed class ChatRequest
{
  internal string prompt, cloudPrompt, fallback, style;
  internal bool local;
  internal OnlineHost host;
}

internal sealed class ChatRoute
{
  readonly Dialogue chat;
  readonly string room;
  readonly List<string> onlineOnly = new List<string>();
  internal OnlineHost host;
  long retryAfter;
  internal bool Cooling
  {
    get
    {
      return select == ChatPath.Automatic && Companion.time.ElapsedMilliseconds < retryAfter;
    }
  }

  internal string lastModel = "";
  internal ChatPath select;
  internal ChatRoute(Dialogue dialogue)
  {
    chat = dialogue;
    room = Path.Combine(chat.friend.save.Root, "chat-empty");
    select = (ChatPath)chat.friend.save.Num("route", chat.friend.save.Yes("local") ? 0 : 2, 0, 2);
  }

  internal bool Linked
  {
    get
    {
      return !Cooling && select == ChatPath.Automatic && host != null && host.open();
    }
  }

  internal bool CanRun
  {
    get
    {
      return select != ChatPath.Simple;
    }
  }

  internal void ResetCloud()
  {
    onlineOnly.Clear();
    lastModel = "";
  }

  internal void Change(ChatPath value)
  {
    ResetCloud();
    retryAfter = 0;
    select = value;
    chat.friend.save.Set("route", (int)value);
    chat.friend.save.Flush(true);
    RefreshHost();
  }

  internal void RefreshHost()
  {
    if (select != ChatPath.Automatic)
    {
      host = null;
      return;
    }

    if (host != null && host.open())
      return;
    ResetCloud();
    retryAfter = 0;
    host = OnlineHost.Current();
  }

  internal ChatRequest Prepare(string query, bool allowOnline = true)
  {
    var req = new ChatRequest
    {
      fallback = chat.Fallback(query),
      local = CanRun && chat.model.Available
    };
    if (req.local)
      req.prompt = chat.Prompt(query);
    if (allowOnline && Linked)
    {
      req.host = host;
      // Never pass the offline-model prompt, memory store, personal settings,
      // user files, local-only turns or work events into an online turn.
      req.style = chat.friend.StyleText;
      req.cloudPrompt = CodexTalk.UserText(onlineOnly, query);
    }

    return req;
  }

  internal ChatAnswer Generate(ChatRequest req, CancellationToken stop, Action<string> connected, Action switching)
  {
    stop.ThrowIfCancellationRequested();
    if (req.host != null)
    {
      try
      {
        var value = new CodexTalk(room, req.host.program, req.host.open, stop, connected, req.style).Reply(req.cloudPrompt);
        stop.ThrowIfCancellationRequested();
        if (req.host.open())
          return new ChatAnswer
          {
            kind = AnswerKind.Codex,
            text = value.text,
            model = value.model
          };
      }
      catch (OperationCanceledException)
      {
        throw;
      }
      catch (Exception)
      {
        stop.ThrowIfCancellationRequested();
      }

      if (switching != null)
        switching();
    }

    if (req.local)
      try
      {
        var value = chat.model.Generate(req.prompt, stop);
        stop.ThrowIfCancellationRequested();
        if (String.IsNullOrWhiteSpace(value))
          throw new InvalidDataException();
        return new ChatAnswer
        {
          kind = AnswerKind.Local,
          text = value,
          dropped = req.host != null
        };
      }
      catch (OperationCanceledException)
      {
        throw;
      }
      catch (Exception)
      {
        stop.ThrowIfCancellationRequested();
      }

    return new ChatAnswer
    {
      kind = AnswerKind.Simple,
      text = req.fallback,
      dropped = req.host != null
    };
  }

  internal void Accept(string q, ChatAnswer reply)
  {
    if (reply == null)
      return;
    if (reply.kind == AnswerKind.Local)
      chat.Include(q, reply.text);
    if (reply.kind == AnswerKind.Codex)
    {
      onlineOnly.Add(LocalBrain.Clean(q, 280));
      onlineOnly.Add(LocalBrain.Clean(reply.text, 224));
      while (onlineOnly.Count > 6)
        onlineOnly.RemoveRange(0, 2);
      lastModel = reply.model ?? "";
    }
    else
    {
      ResetCloud();
      if (reply.dropped && host != null && host.open())
        retryAfter = Companion.time.ElapsedMilliseconds + 43000;
    }
  }
}
