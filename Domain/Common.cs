namespace AshPro.Api.Domain
{
    /// <summary>Rows that record who created them and when (stamped by <c>AuditStampInterceptor</c>).</summary>
    public interface ICreationAudited
    {
        DateTime CreatedAt { get; set; }
        Guid? CreatedBy { get; set; }
    }

    /// <summary>Rows that also record their last modification.</summary>
    public interface IModificationAudited : ICreationAudited
    {
        DateTime? UpdatedAt { get; set; }
        Guid? UpdatedBy { get; set; }
    }

    /// <summary>Rows hidden by a global query filter once <see cref="DeletedAt"/> is set.</summary>
    public interface ISoftDeletable
    {
        DateTime? DeletedAt { get; set; }
    }

    /// <summary>Rows that can be voided with a reason instead of being deleted.</summary>
    public interface ICancellable
    {
        DateTime? CancelledAt { get; set; }
        Guid? CancelledBy { get; set; }
        string? CancellationReason { get; set; }
    }

    public abstract class AuditedEntity : IModificationAudited
    {
        public DateTime CreatedAt { get; set; }
        public Guid? CreatedBy { get; set; }
        public DateTime? UpdatedAt { get; set; }
        public Guid? UpdatedBy { get; set; }
    }
}
