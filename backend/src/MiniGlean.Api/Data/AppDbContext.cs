using System.Linq.Expressions;
using Microsoft.EntityFrameworkCore;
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

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<WorkspaceRole>().HaveConversion<string>().HaveMaxLength(20);
        builder.Properties<DocumentStatus>().HaveConversion<string>().HaveMaxLength(20);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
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
