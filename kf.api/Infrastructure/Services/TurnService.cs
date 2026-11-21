using KnightFight.Api.Models.Mappers;
using KnightFight.Api.Models.Responses;
using KnightFight.Game.Management;
using KnightFight.Game.Engine;
using Microsoft.Extensions.Logging;

namespace KnightFight.Api.Infrastructure.Services;

/// <summary>
/// Drives the shared turn clock over every live match.
/// The turn rules live in the engine; this service only paces them and hands every
/// resolved turn to the subscribers of the match it belongs to.
/// </summary>
public class TurnService : ITurnService
{
    private readonly IGameManager _gameManager;
    private readonly IMatchEventBroker _matchEvents;
    private readonly ILogger<TurnService> _logger;

    private CancellationTokenSource? _cts;
    private Task? _runningTask;

    // readme: "each turn lasts 0.5 seconds"
    private const int _defaultTurnIntervalMs = 500;
    // Game-dev: guard against a config typo turning the clock into a busy loop.
    private const int _minTurnIntervalMs = 50;

    private int _turnIntervalMs;

    public TurnService(
        IGameManager gameManager,
        IMatchEventBroker matchEvents,
        ILogger<TurnService> logger,
        IConfiguration configuration)
    {
        _gameManager = gameManager;
        _matchEvents = matchEvents;
        _logger = logger;
        _turnIntervalMs = Math.Max(
            _minTurnIntervalMs,
            configuration.GetValue("TurnSettings:IntervalMs", _defaultTurnIntervalMs));
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        _cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        // Game-dev: an async method with no await point runs eagerly on the caller, which
        // would hold up app startup forever. Task.Run puts the clock on its own worker.
        _runningTask = Task.Run(async () => await RunTurnsAsync(_cts.Token));
        _logger.LogInformation(
            "Turn service started, resolving a turn every {IntervalMs} ms",
            _turnIntervalMs);
        return Task.CompletedTask;
    }

    public async Task RunTurnsAsync(CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                await ResolveTurnsAsync();
                await Task.Delay(_turnIntervalMs, cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Turn service loop stopped");
        }
    }

    private async Task ResolveTurnsAsync()
    {
        // The manager only ticks in-progress matches; finished ones keep their snapshot
        // so the match endpoints can still report the result.
        foreach (var (gameId, result) in _gameManager.TickAllActiveGames())
        {
            // The events of a resolved turn are the narration of the match - the stream
            // hands them to whoever is watching.
            await _matchEvents.PublishAsync(new MatchEventFrameDto(
                gameId.ToString(),
                "turn",
                result.TurnNumber,
                result.Events.Select(MatchMapper.ToDto).ToList(),
                MatchMapper.ToDto(result.StateAfterTurn)));

            _logger.LogDebug(
                "Match {GameId} turn {TurnNumber}: actions {Action1}/{Action2}, events {Events}, status {Status}",
                gameId,
                result.TurnNumber,
                result.Fighter1Action,
                result.Fighter2Action,
                result.Events.Count,
                result.StateAfterTurn.Status);
        }
    }

    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _cts?.Cancel();

        try
        {
            if (_runningTask != null)
            {
                await _runningTask;
            }
        }
        catch (Exception)
        {
            // Expected: the loop unwinds when the stop token is cancelled.
        }

        _logger.LogInformation("Turn service stopped");
    }

    public void Dispose()
    {
        _cts?.Dispose();
    }
}
