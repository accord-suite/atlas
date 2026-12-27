namespace Accord.Domain;

public abstract class SoftDeletableEntity
{
    public DateTimeOffset? DeletedAt { get; set; }
    public Guid? DeletedByUserId { get; set; }
}
