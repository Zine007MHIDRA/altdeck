using ROROROblox.Core;

namespace ROROROblox.App.Rejoin;

/// <summary>
/// What auto rejoin has been told: which private server an account goes back to, and whether the main
/// account may be rejoined at all.
/// </summary>
internal sealed class RejoinPreferences(IAltDeckSettings settings, IPrivateServerStore servers)
{
    private IReadOnlyDictionary<string, string> _homes = new Dictionary<string, string>();

    /// <summary>The main account may be rejoined. As last read; off until then.</summary>
    public bool MainAllowed { get; private set; }

    public async Task RefreshAsync()
    {
        MainAllowed = await settings.GetRejoinMainAsync().ConfigureAwait(false);
        _homes = await settings.GetHomeServersAsync().ConfigureAwait(false);
    }

    public Guid? HomeOf(Guid accountId) =>
        _homes.TryGetValue(accountId.ToString("N"), out var server) && Guid.TryParse(server, out var id) ? id : null;

    /// <summary>Sets the account's home server, or clears it with null.</summary>
    public async Task SetHomeAsync(Guid accountId, Guid? serverId)
    {
        var next = new Dictionary<string, string>(await settings.GetHomeServersAsync().ConfigureAwait(false));
        if (serverId is { } id)
        {
            next[accountId.ToString("N")] = id.ToString("N");
        }
        else
        {
            next.Remove(accountId.ToString("N"));
        }

        await settings.SetHomeServersAsync(next).ConfigureAwait(false);
        _homes = next;
    }

    /// <summary>Where the account goes back to. Null when it has no home, or that server is no longer saved.</summary>
    public async Task<LaunchTarget?> HomeTargetAsync(Guid accountId)
    {
        if (HomeOf(accountId) is not { } id || await servers.GetAsync(id).ConfigureAwait(false) is not { } server)
        {
            return null;
        }

        return new LaunchTarget.PrivateServer(server.PlaceId, server.Code, server.CodeKind);
    }

    public Task<IReadOnlyList<SavedPrivateServer>> ServersAsync() => servers.ListAsync();
}
