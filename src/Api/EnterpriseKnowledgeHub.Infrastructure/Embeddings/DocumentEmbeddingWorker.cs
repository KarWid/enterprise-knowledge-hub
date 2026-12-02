using EnterpriseKnowledgeHub.Modules.Knowledge.Application.Documents.Embeddings;
using EnterpriseKnowledgeHub.Modules.Knowledge.Persistence;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace EnterpriseKnowledgeHub.Infrastructure.Embeddings;

public sealed class DocumentEmbeddingWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<DocumentEmbeddingWorkerOptions> workerOptions,
    IOptions<EmbeddingOptions> embeddingOptions,
    ILogger<DocumentEmbeddingWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!workerOptions.Value.Enabled || !embeddingOptions.Value.Enabled)
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await RunUntilIdleAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception)
            {
                logger.LogError("Document embedding maintenance could not access its dependencies. Retrying on the next poll.");
            }

            // PollSeconds is the delay between processing passes. Slots claim jobs immediately within a pass.
            try
            {
                await Task.Delay(TimeSpan.FromSeconds(workerOptions.Value.PollSeconds), stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    public async Task RunUntilIdleAsync(CancellationToken ct)
    {
        if (!workerOptions.Value.Enabled || !embeddingOptions.Value.Enabled)
        {
            return;
        }

        await using (var cleanupScope = scopeFactory.CreateAsyncScope())
        {
            var store = cleanupScope.ServiceProvider.GetRequiredService<IEmbeddingJobStore>();
            await store.CleanupAsync(ct);
        }

        // Validate the deployment once before any jobs are claimed in this pass.
        if (!await IsDeploymentReadyAsync(ct))
        {
            return;
        }

        // Discovery queues a bounded page of chunk sets per round. Repeat discovery after the slots drain
        // so any remaining chunk sets can be picked up in the same pass.
        while (!ct.IsCancellationRequested)
        {
            await using (var discoveryScope = scopeFactory.CreateAsyncScope())
            {
                var scheduler = discoveryScope.ServiceProvider.GetRequiredService<IEmbeddingJobScheduler>();
                await scheduler.DiscoverAsync(ct);
            }

            // Each slot claims one job at a time with its own scoped DbContext.
            var claimedCounts = await Task.WhenAll(Enumerable.Range(0, workerOptions.Value.Concurrency).Select(_ => DrainSlotAsync(ct)));

            // A round with zero claims returns control to the polling loop.
            if (claimedCounts.Sum() == 0)
            {
                return;
            }
        }
    }

    private async Task<bool> IsDeploymentReadyAsync(CancellationToken ct)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var provider = scope.ServiceProvider.GetRequiredService<IEmbeddingProvider>();

        try
        {
            await provider.ValidateDeploymentAsync(ct);
            return true;
        }
        catch (EmbeddingDeploymentException ex)
        {
            var settings = embeddingOptions.Value;
            logger.Log(
                ex.Transient ? LogLevel.Warning : LogLevel.Error,
                "Embedding deployment readiness blocked ({FailureKind}) for {DeploymentName}. Code {ErrorCode}. " +
                "ARM HTTP status {HttpStatusCode}. Expected model {Model} version {ModelVersion}. {DiagnosticDetail} Jobs remain unclaimed.",
                ex.Transient ? "temporary" : "operator action required",
                settings.DeploymentName,
                ex.ErrorCode,
                ex.HttpStatusCode,
                settings.Model,
                settings.ModelVersion,
                ex.DiagnosticDetail);
            return false;
        }
    }

    /// <summary>
    /// Processes one job at a time and immediately attempts the next claim.
    /// Returns the number of claims when the slot exits normally.
    /// </summary>
    private async Task<int> DrainSlotAsync(CancellationToken ct)
    {
        var claimedJobCount = 0;

        while (!ct.IsCancellationRequested)
        {
            await using var jobScope = scopeFactory.CreateAsyncScope();
            var store = jobScope.ServiceProvider.GetRequiredService<IEmbeddingJobStore>();
            
            var job = await store.ClaimAsync(ct);
            if (job is null)
            {
                return claimedJobCount;
            }

            claimedJobCount++;

            // Lease renewal can cancel this job while the slot remains available for future claims.
            using var jobLifetime = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var leaseRenewalTask = RenewLeaseAsync(job, jobLifetime);

            try
            {
                if (job.Attempts > workerOptions.Value.MaxAttempts)
                {
                    await store.FailAsync(job, new EmbeddingException("lease_recovery_exhausted", true), ct);
                }
                else
                {
                    var processor = jobScope.ServiceProvider.GetRequiredService<DocumentEmbeddingProcessor>();
                    await processor.ProcessAsync(job, jobLifetime.Token);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                throw;
            }
            catch (OperationCanceledException) when (jobLifetime.IsCancellationRequested)
            {
                // The renewal task cancelled processing because it could not confirm lease ownership.
            }
            catch (EmbeddingLeaseLostException)
            {
                // A store operation detected that this worker no longer owns the lease.
            }
            catch (EmbeddingException ex)
            {
                await store.FailAsync(job, ex, ct);
                logger.LogWarning(
                    "Embedding job {JobId} organization {OrganizationId} attempt {Attempt} failed ({ErrorCode}).",
                    job.Id,
                    job.OrganizationId,
                    job.Attempts,
                    ex.ErrorCode);
            }
            catch (Exception ex)
            {
                var errorCode = ex is OperationCanceledException ? "provider_timeout" : "embedding_dependency_failure";
                await store.FailAsync(job, new EmbeddingException(errorCode, true), ct);
                logger.LogWarning(
                    "Embedding job {JobId} organization {OrganizationId} attempt {Attempt} could not complete.",
                    job.Id,
                    job.OrganizationId,
                    job.Attempts);
            }
            finally
            {
                jobLifetime.Cancel();
                await leaseRenewalTask;
            }
        }

        return claimedJobCount;
    }

    private async Task RenewLeaseAsync(DocumentEmbeddingJob job, CancellationTokenSource jobLifetime)
    {
        try
        {
            while (true)
            {
                await Task.Delay(TimeSpan.FromSeconds(workerOptions.Value.RenewalSeconds), jobLifetime.Token);

                // Use a separate scope because processing may be using its DbContext at the same time.
                await using var renewalScope = scopeFactory.CreateAsyncScope();
                var store = renewalScope.ServiceProvider.GetRequiredService<IEmbeddingJobStore>();

                if (!await store.RenewAsync(job, jobLifetime.Token))
                {
                    jobLifetime.Cancel();
                    return;
                }
            }
        }
        catch (OperationCanceledException) when (jobLifetime.IsCancellationRequested)
        {
            // Processing finished or the host is shutting down.
        }
        catch (Exception)
        {
            // Stop processing when the store cannot confirm lease ownership.
            jobLifetime.Cancel();
            logger.LogWarning("Embedding job {JobId} stopped because its lease could not be renewed.", job.Id);
        }
    }
}
