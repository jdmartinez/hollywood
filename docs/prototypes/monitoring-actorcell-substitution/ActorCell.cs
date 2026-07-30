#nullable enable

using System.Diagnostics;

namespace MonitoringActorCellSubstitutionPrototype;

internal class ActorCell
{
    private readonly Queue<Envelope> _mailbox = new();
    private readonly Func<ActorInstance> _factory;
    private readonly Action<Exception>? _onFailure;
    private readonly TaskCompletionSource _stopped = new(
        TaskCreationOptions.RunContinuationsAsynchronously);
    private ActorInstance _actor;
    private LocalActorRef? _self;
    private Envelope? _selected;
    private bool _actorCleaned;
    private Task? _finalStop;
    private int _incarnation = 1;

    public ActorCell(Func<ActorInstance> factory, Action<Exception>? onFailure = null)
    {
        _factory = factory;
        _onFailure = onFailure;
        _actor = factory();
    }

    protected LocalActorRef Self => _self!;
    protected ActorInstance Actor => _actor;
    protected CellState State { get; private set; } = CellState.Accepting;

    public void Attach(LocalActorRef self) => _self = self;

    public async Task StartAsync()
    {
        await InvokeLifecycleAsync("initial PreStart", _actor.PreStart);
        await InvokeLifecycleAsync("initial recovery", _actor.Recover);
    }

    public CellSnapshot Snapshot() => new(
        GetType().Name,
        State,
        _mailbox.Count,
        _selected is not null,
        _incarnation);

    public bool Enqueue(object message, IActorRefMachine sender)
    {
        if (State is not CellState.Accepting)
        {
            ObserveMailbox("rejected", _mailbox.Count);
            return false;
        }

        _mailbox.Enqueue(CreateEnvelope(message, sender));
        ObserveMailbox("enqueued", _mailbox.Count);
        return true;
    }

    public virtual Task<T> Ask<T>(object message, CancellationToken cancellationToken)
    {
        if (cancellationToken.IsCancellationRequested)
            return Task.FromCanceled<T>(cancellationToken);

        var reply = new ReplyRef<T>(cancellationToken);
        Enqueue(message, reply);
        return reply.Task;
    }

    protected virtual Envelope CreateEnvelope(object message, IActorRefMachine sender) =>
        new(message, sender);

    public bool SelectNext()
    {
        if (State is not CellState.Accepting || _selected is not null || _mailbox.Count == 0)
            return false;

        _selected = _mailbox.Dequeue();
        ObserveMailbox("selected", _mailbox.Count);
        return true;
    }

    public async Task ProcessNextAsync()
    {
        if (SelectNext())
            await ProcessSelectedAsync();
    }

    public async Task ProcessSelectedAsync()
    {
        if (_selected is null)
            return;

        var envelope = _selected;
        var outcome = await InvokeReceiveAsync(envelope);
        if (outcome.Failed)
            await RestartAsync();

        _selected = null;
        if (State is CellState.Stopping)
            await FinalStopAsync();
    }

    protected virtual async ValueTask<ReceiveOutcome> InvokeReceiveAsync(Envelope envelope)
    {
        var previous = ActorExecution.Enter(Self, envelope.Sender, this, null);
        try
        {
            if (!await _actor.Receive(envelope.Message))
                ReportUnhandled(envelope);
            return new ReceiveOutcome(null);
        }
        catch (Exception exception)
        {
            ReportFailure(exception);
            return new ReceiveOutcome(exception);
        }
        finally
        {
            ActorExecution.Exit(previous);
        }
    }

    protected virtual void ReportFailure(Exception exception) => _onFailure?.Invoke(exception);
    protected virtual void ReportUnhandled(Envelope envelope) { }
    protected virtual void ObserveMailbox(string operation, int depth) { }

    protected virtual ValueTask InvokeLifecycleAsync(string phase, Func<ValueTask> action) =>
        action();

    private async Task RestartAsync()
    {
        await InvokeLifecycleAsync("failed-instance PostStop", _actor.PostStop);
        _actorCleaned = true;
        if (State is not CellState.Accepting)
            return;

        _actor = _factory();
        _actorCleaned = false;
        _incarnation++;
        ActorCreated("replacement construction");
        await InvokeLifecycleAsync("replacement PreStart", _actor.PreStart);
        await InvokeLifecycleAsync("replacement recovery", _actor.Recover);
    }

    protected virtual void ActorCreated(string operation) { }

    public Task RequestStopAsync()
    {
        if (State is CellState.Stopped)
            return Task.CompletedTask;
        if (State is CellState.Stopping)
            return _stopped.Task;

        State = CellState.Stopping;
        ObserveMailbox("input closed", _mailbox.Count);
        if (_selected is null)
            _finalStop = FinalStopAsync();
        return _stopped.Task;
    }

    private async Task FinalStopAsync()
    {
        if (!_actorCleaned)
            await InvokeLifecycleAsync("final PostStop", _actor.PostStop);

        while (_mailbox.TryDequeue(out _))
            ObserveMailbox("discarded", _mailbox.Count);

        State = CellState.Stopped;
        ObserveMailbox("stopped", 0);
        _stopped.TrySetResult();
    }
}
