using Microsoft.Agents.AI.Workflows;

namespace Agentry.Orchestration.Execution;

internal static class NativeWorkflowRunner
{
    internal static async Task<WorkflowAttempt> ExecuteAsync(
        AIWorkflow definition,
        WorkflowInput input,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var state = new WorkflowRunState(input);
        await using var run = await InProcessExecution.RunAsync(
            BuildWorkflow(definition), state, cancellationToken: cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();

        var events = run.OutgoingEvents.ToList();

        if (events.OfType<ExecutorFailedEvent>().FirstOrDefault() is { } stepFailure)
        {
            throw new InvalidOperationException(
                $"Workflow '{definition.Id}' failed in step '{stepFailure.ExecutorId}'.", stepFailure.Data);
        }

        if (events.OfType<WorkflowErrorEvent>().FirstOrDefault() is { } workflowFailure)
        {
            throw new InvalidOperationException(
                $"Workflow '{definition.Id}' failed outside a step.", workflowFailure.Exception);
        }

        if (state.Status is not { } status)
        {
            throw new InvalidOperationException($"Workflow '{definition.Id}' ended without a declared terminal result.");
        }

        return new WorkflowAttempt(state.AttemptId, definition.Id, input, status, state.Steps);
    }

    private static Workflow BuildWorkflow(AIWorkflow definition)
    {
        var bindings = definition.Steps.ToDictionary(
            step => step.Id,
            step => BindStep(definition, step),
            StringComparer.Ordinal);
        var builder = new WorkflowBuilder(bindings[definition.StartStepId]);

        foreach (var transition in definition.Transitions)
        {
            if (transition.ToStepId is not null)
            {
                builder.AddEdge<WorkflowRunState>(
                    bindings[transition.FromStepId],
                    bindings[transition.ToStepId],
                    state => state is { Status: null } && state.Steps[^1].Result.Outcome == transition.Outcome);
            }
        }

        return builder.Build();
    }

    private static ExecutorBinding BindStep(AIWorkflow definition, WorkflowStep step)
    {
        Func<WorkflowRunState, CancellationToken, ValueTask<WorkflowRunState>> execute = async (state, cancellationToken) =>
        {
            var context = state.CreateContext(step.Id);

            if (context.Iteration > definition.MaxIterations)
            {
                state.Status = WorkflowAttemptStatus.Exhausted;
                return state;
            }

            var result = await step.Agent.RunAsync(context, cancellationToken).ConfigureAwait(false);
            state.Steps.Add(new StepExecutionResult(step.Id, context.Iteration, result));
            var transition = definition.Transitions.Single(
                transition => transition.FromStepId == step.Id && transition.Outcome == result.Outcome);

            if (transition.ToStepId is null)
            {
                state.Status = result.Outcome == StepOutcome.Completed
                    ? WorkflowAttemptStatus.Completed
                    : WorkflowAttemptStatus.NeedsRework;
            }

            return state;
        };

        return execute.BindAsExecutor(step.Id);
    }
}
