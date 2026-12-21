using auth_service.Data;
using MassTransit;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace auth_service.Infrastructure.Persistence;

public class User : IdentityUser
{
    public string? DisplayName { get; set; }
}

public class Role : IdentityRole
{
}

public class AuthDbContext : IdentityDbContext<User, Role, string>
{
    public AuthDbContext(DbContextOptions<AuthDbContext> options) : base(options)
    {
    }

    public DbSet<SessionEntity> Sessions { get; set; }
    public DbSet<SecurityAuditLog> SecurityAuditLogs { get; set; }
    public DbSet<UserProfile> UserProfiles { get; set; }

    protected override void OnModelCreating(ModelBuilder mb)
    {
        base.OnModelCreating(mb);
        mb.AddInboxStateEntity();
        mb.AddOutboxMessageEntity();
        mb.AddOutboxStateEntity();
        mb.Entity<User>(e =>
        {
            e.ToTable("users");
            e.Property(x => x.DisplayName).HasMaxLength(120);
        });
        mb.Entity<Role>().ToTable("roles");
        mb.Entity<IdentityUserRole<string>>().ToTable("user_roles");
        mb.Entity<IdentityUserClaim<string>>().ToTable("user_claims");
        mb.Entity<IdentityUserLogin<string>>().ToTable("user_logins");
        mb.Entity<IdentityRoleClaim<string>>().ToTable("role_claims");
        mb.Entity<IdentityUserToken<string>>().ToTable("user_tokens");

        mb.Entity<SessionEntity>().ToTable("sessions");

        mb.Entity<SessionEntity>(e =>
        {
            e.HasKey(x => new { x.UserId, x.DeviceId });
            e.HasIndex(x => x.UserId);
            e.HasIndex(x => x.DeviceId);
            e.HasIndex(x => new { x.UserId, x.DeviceId });
            e.HasOne(x => x.user)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        mb.Entity<SecurityAuditLog>(e =>
        {
            e.ToTable("security_audit_logs");
            e.HasKey(x => x.Id);
            e.Property(x => x.Action).HasMaxLength(128).IsRequired();
            e.Property(x => x.ActorUserId).HasMaxLength(128);
            e.Property(x => x.TargetUserId).HasMaxLength(128);
            e.Property(x => x.IpAddress).HasMaxLength(64);
            e.Property(x => x.UserAgent).HasMaxLength(512);
            e.HasIndex(x => x.CreatedAtUtc);
            e.HasIndex(x => x.Action);
            e.HasIndex(x => x.ActorUserId);
            e.HasIndex(x => x.TargetUserId);
        });

        mb.Entity<UserProfile>(e =>
        {
            e.ToTable("user_profiles");
            e.HasKey(x => x.UserId);
            e.Property(x => x.DisplayName).HasMaxLength(120);
            e.Property(x => x.CurrentLevel).HasMaxLength(64);
            e.Property(x => x.StudyFocus).HasMaxLength(256);
            e.HasOne(x => x.User)
                .WithOne()
                .HasForeignKey<UserProfile>(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}