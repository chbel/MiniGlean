namespace MiniGlean.Api.Domain;

/// <summary>Ordered by privilege, so roles can be compared with &gt;=.</summary>
public enum WorkspaceRole { Member = 0, Admin = 1, Owner = 2 }

public enum MessageRole { User, Assistant }

public enum DocumentStatus { Queued, Processing, Ready, Failed }
