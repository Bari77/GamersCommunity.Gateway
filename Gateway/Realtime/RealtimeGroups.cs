namespace Gateway.Realtime;

public static class RealtimeGroups
{
    /// <summary>
    /// Visitors following the looking-for-group feed of a game, by microservice id.
    /// </summary>
    public static string Lfg(string game) => $"lfg:{game.ToLowerInvariant()}";

    public static string User(string keycloakSubject)
    {
        if (Guid.TryParse(keycloakSubject, out var guid))
            return $"user:{guid:D}";

        return $"user:{keycloakSubject}";
    }
}
