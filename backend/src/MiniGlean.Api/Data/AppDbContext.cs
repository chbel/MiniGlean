using System.Linq.Expressions;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using MiniGlean.Api.Auth;
using MiniGlean.Api.Domain;

namespace MiniGlean.Api.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options, CurrentUser current) : DbContext(options)
{
    public Guid CurrentWorkspaceId => current.WorkspaceId;

    public DbSet<Workspace> Workspaces => Set<Workspace>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Membership> Memberships => Set<Membership>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<Invitation> Invitations => Set<Invitation>();
    public DbSet<Collection> Collections => Set<Collection>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<DocumentFile> DocumentFiles => Set<DocumentFile>();

    public DbSet<Passage> Passages => Set<Passage>();
    public DbSet<Conversation> Conversations => Set<Conversation>();
    public DbSet<Message> Messages => Set<Message>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<WorkspaceRole>().HaveConversion<string>().HaveMaxLength(20);
        builder.Properties<MessageRole>().HaveConversion<string>().HaveMaxLength(20);
        builder.Properties<DocumentStatus>().HaveConversion<string>().HaveMaxLength(20);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        b.HasPostgresExtension("vector");

        b.Entity<Workspace>().Property(x => x.Name).HasMaxLength(80);

        b.Entity<User>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(80);
            e.Property(x => x.Email).HasMaxLength(254);
            e.HasIndex(x => x.Email).IsUnique();
        });

        b.Entity<Membership>(e =>
        {
            e.HasKey(x => new { x.UserId, x.WorkspaceId });
            e.HasIndex(x => x.WorkspaceId);
        });

        b.Entity<RefreshToken>(e =>
        {
            e.HasIndex(x => x.TokenHash).IsUnique();
            e.HasIndex(x => x.FamilyId);
            e.HasOne<Workspace>().WithMany().HasForeignKey(x => x.WorkspaceId);
        });

        b.Entity<Invitation>(e =>
        {
            e.Property(x => x.Email).HasMaxLength(254);
            e.HasIndex(x => x.TokenHash).IsUnique();
        });

        b.Entity<Collection>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(60);
            e.HasIndex(x => new { x.WorkspaceId, x.Name }).IsUnique();
        });

        b.Entity<Document>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(200);
            e.Property(x => x.FileName).HasMaxLength(255);
            e.Property(x => x.Extension).HasMaxLength(10);
            e.HasIndex(x => new { x.WorkspaceId, x.ContentHash }).IsUnique();
            e.HasIndex(x => x.Status);
            e.HasOne(x => x.Collection).WithMany().HasForeignKey(x => x.CollectionId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.UploadedBy).WithMany().HasForeignKey(x => x.UploadedById).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.File).WithOne().HasForeignKey<DocumentFile>(x => x.DocumentId);
        });

        b.Entity<DocumentFile>().HasKey(x => x.DocumentId);

        b.Entity<Passage>(e =>
        {
            // No approximate vector index on purpose: an exact scan of one workspace is fast at this size
            // and never misses a result, while a shared index can lose matches once filtered by workspace.
            e.Property(x => x.Embedding).HasColumnType($"vector({Passage.EmbeddingSize})");
            e.HasGeneratedTsVectorColumn(x => x.SearchVector, "simple", x => x.Text).HasIndex(x => x.SearchVector).HasMethod("GIN");
            e.HasIndex(x => new { x.DocumentId, x.Index }).IsUnique();
        });

        b.Entity<Conversation>(e =>
        {
            e.Property(x => x.Title).HasMaxLength(120);
            e.HasIndex(x => new { x.UserId, x.UpdatedAt });
            e.HasOne<User>().WithMany().HasForeignKey(x => x.UserId);
        });

        b.Entity<Message>().HasIndex(x => x.CreatedAt);
        b.Entity<Message>().Property(x => x.Sources).HasColumnType("jsonb").HasConversion(
            v => JsonSerializer.Serialize(v, JsonSerializerOptions.Web),
            v => JsonSerializer.Deserialize<List<Source>>(v, JsonSerializerOptions.Web)!,
            new ValueComparer<List<Source>>((a, c) => a!.SequenceEqual(c!), v => v.Count, v => v.ToList()));

        foreach (var type in b.Model.GetEntityTypes().Select(t => t.ClrType).Where(typeof(IWorkspaceOwned).IsAssignableFrom).ToList())
        {
            // e => e.WorkspaceId == this.CurrentWorkspaceId, for every workspace-owned entity, so none can be forgotten.
            var e = Expression.Parameter(type, "e");
            var body = Expression.Equal(
                Expression.Property(e, nameof(IWorkspaceOwned.WorkspaceId)),
                Expression.Property(Expression.Constant(this), nameof(CurrentWorkspaceId)));
            b.Entity(type).HasQueryFilter(Expression.Lambda(body, e));
            b.Entity(type).HasOne(typeof(Workspace), type == typeof(Invitation) ? nameof(Invitation.Workspace) : null)
                .WithMany().HasForeignKey(nameof(IWorkspaceOwned.WorkspaceId)).OnDelete(DeleteBehavior.Cascade);
        }
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        GuardWorkspace();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default)
    {
        GuardWorkspace();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);
    }

    private void GuardWorkspace()
    {
        foreach (var entry in ChangeTracker.Entries<IWorkspaceOwned>())
        {
            if (entry.State == EntityState.Added)
            {
                if (CurrentWorkspaceId == Guid.Empty)
                    throw new InvalidOperationException("Workspace data cannot be saved without a current workspace.");
                entry.Entity.WorkspaceId = CurrentWorkspaceId;
            }
            else if (entry.State is EntityState.Modified or EntityState.Deleted
                     && entry.Property(x => x.WorkspaceId).OriginalValue != CurrentWorkspaceId)
            {
                throw new InvalidOperationException("Attempt to change data of another workspace.");
            }
        }
    }
}
