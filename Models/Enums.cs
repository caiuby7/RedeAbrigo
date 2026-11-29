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

    public enum SyncChannel
    {
        LocalHub,
        Cloud
    }

    public enum ShelterKind
    {
        School,
        Gym,
        CommunityCenter,
        ModularCamp,
        Other
    }

    public enum ShelterPhase
    {
        PreCadastro,
        EmVistoria,
        Planejado,
        Apto,
        Ativo,
        Desativado
    }

    public enum ChecklistStatus
    {
        Pendente,
        Conforme,
        NaoConforme
    }

    public enum AptitudeStatus
    {
        Pendente,
        Apto,
        ComPendencias,
        NaoApto
    }
}
