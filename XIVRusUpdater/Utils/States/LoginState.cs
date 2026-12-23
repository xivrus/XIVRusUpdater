using System;
using System.Collections.Generic;
using System.Text;

namespace XIVRusUpdater.Utils.State;

public class LoginState : IDisposable
{
    public bool IsLoggedIn { get; private set; }
    public ulong? PlayerId { get; private set; }

    public event Action? Login;
    public event Action? Logout;

    public LoginState()
    {
        Plugin.clientState.Login += OnLogin;
        Plugin.clientState.Logout += OnLogout;

        if (Plugin.clientState.IsLoggedIn) OnLogin();
    }

    public void Dispose()
    {
        Plugin.clientState.Login -= OnLogin;
        Plugin.clientState.Logout -= OnLogout;
    }

    private unsafe void OnLogin()
    {
        if (IsLoggedIn) return;

        var playerState = Plugin.playerState;
        if(playerState.IsLoaded)
        {
            PlayerId = playerState.ContentId;
            IsLoggedIn = true;
            Login?.Invoke();
            return;
        }

        Plugin.Log.Error("Failed to recieve player data");
    }

    private void OnLogout(int type, int code)
    {
        if (!IsLoggedIn) return;

        PlayerId = null;
        IsLoggedIn = false;
        Logout?.Invoke();
    }
}
