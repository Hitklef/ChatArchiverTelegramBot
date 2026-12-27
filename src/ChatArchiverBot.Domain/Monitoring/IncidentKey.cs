namespace ChatArchiverBot.Domain.Monitoring;

/// <summary>What exactly is broken: the kind of trouble and, when it concerns one chat, that chat.</summary>
public readonly record struct IncidentKey(IncidentKind Kind, string Subject = "")
{
    public override string ToString() => Subject.Length == 0 ? Kind.ToString() : $"{Kind}:{Subject}";
}
