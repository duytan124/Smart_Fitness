namespace SmartFitness.Core.Interfaces;

public interface IMemberLockHook
{
    Task OnMemberLockedAsync(Guid memberId, string reason, CancellationToken ct = default);
}
