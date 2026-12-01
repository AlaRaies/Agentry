namespace Agentry.Orchestration;

public sealed class AIWorkflowBuilder
{
    private readonly string _id;
    private readonly int _maxIterations;
    private readonly Dictionary<string, WorkflowStep> _steps = new(StringComparer.Ordinal);
    private readonly List<WorkflowTransition> _transitions = [];
    private WorkflowStep? _start;

    /// <param name="id">Identity of the workflow definition.</param>
    /// <param name="maxIterations">Maximum invocations of each step in a run; bounds every cycle.</param>
    public AIWorkflowBuilder(string id, int maxIterations = 3)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxIterations, 1);

        _id = id;
        _maxIterations = maxIterations;
    }

    public WorkflowStep AgentStep(string id, WorkflowAgent agent)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(id);
        ArgumentNullException.ThrowIfNull(agent);

        var step = new WorkflowStep(id, agent);

        if (!_steps.TryAdd(id, step))
        {
            throw new ArgumentException($"Step '{id}' is already defined.", nameof(id));
        }

        return step;
    }

    public AIWorkflowBuilder StartWith(WorkflowStep step)
    {
        RequireOwnedStep(step);
        _start = step;
        return this;
    }

    public AIWorkflowBuilder Connect(WorkflowStep from, StepOutcome outcome, WorkflowStep to)
    {
        RequireOwnedStep(from);
        RequireOwnedStep(to);
        AddTransition(from, outcome, to.Id);
        return this;
    }

    public AIWorkflowBuilder EndWith(WorkflowStep step, StepOutcome outcome = StepOutcome.Completed)
    {
        RequireOwnedStep(step);
        AddTransition(step, outcome, null);
        return this;
    }

    public AIWorkflow Build()
    {
        if (_start is null)
        {
            throw new InvalidOperationException("A starting step is required.");
        }

        foreach (var step in _steps.Values)
        {
            foreach (var outcome in Enum.GetValues<StepOutcome>())
            {
                if (!_transitions.Any(transition => transition.FromStepId == step.Id && transition.Outcome == outcome))
                {
                    throw new InvalidOperationException($"Step '{step.Id}' has no declared route for '{outcome}'.");
                }
            }
        }

        var reachable = GetReachableSteps(_start.Id);

        if (reachable.Count != _steps.Count)
        {
            throw new InvalidOperationException("Every step must be reachable from the starting step.");
        }

        return new AIWorkflow(_id, _start.Id, _maxIterations, _steps.Values.ToArray(), _transitions.ToArray());
    }

    private void RequireOwnedStep(WorkflowStep step)
    {
        ArgumentNullException.ThrowIfNull(step);

        if (!_steps.TryGetValue(step.Id, out var registered) || !ReferenceEquals(registered, step))
        {
            throw new ArgumentException("The step belongs to another workflow definition.", nameof(step));
        }
    }

    private void AddTransition(WorkflowStep from, StepOutcome outcome, string? target)
    {
        if (!Enum.IsDefined(outcome))
        {
            throw new ArgumentOutOfRangeException(nameof(outcome));
        }

        if (_transitions.Any(transition => transition.FromStepId == from.Id && transition.Outcome == outcome))
        {
            throw new InvalidOperationException($"Step '{from.Id}' already has a route for '{outcome}'.");
        }

        _transitions.Add(new WorkflowTransition(from.Id, outcome, target));
    }

    private HashSet<string> GetReachableSteps(string startId)
    {
        var reachable = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<string>();
        pending.Push(startId);

        while (pending.TryPop(out var stepId))
        {
            if (!reachable.Add(stepId))
            {
                continue;
            }

            foreach (var transition in _transitions.Where(transition => transition.FromStepId == stepId))
            {
                if (transition.ToStepId is not null)
                {
                    pending.Push(transition.ToStepId);
                }
            }
        }

        return reachable;
    }
}
