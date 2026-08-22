namespace NonogramWeb.Services;

public class LobbyReaper : BackgroundService
{
    private static readonly TimeSpan SweepInterval = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan EmptyGracePeriod = TimeSpan.FromSeconds(60);

    private readonly LobbyManager _lobbies;

    public LobbyReaper(LobbyManager lobbies)
    {
        _lobbies = lobbies;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(SweepInterval);

        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            _lobbies.RemoveEmptyLobbies(EmptyGracePeriod);
        }
    }
}
