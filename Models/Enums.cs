namespace RedeAbrigo.Models
{
    public enum MemberStatus
    {
        CheckedIn,
        CheckedOut,
        Transferred
    }

    public enum SyncStatus
    {
        Pending,
        Synced,
        Failed
    }

    public enum OperationType
    {
        Create,
        Update,
        Delete
    }
}
