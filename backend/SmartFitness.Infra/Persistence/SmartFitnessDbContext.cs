using SmartFitness.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace SmartFitness.Infra.Persistence;

public class SmartFitnessDbContext(DbContextOptions<SmartFitnessDbContext> options) : DbContext(options)
{
    public DbSet<EventLog> EventLogs => Set<EventLog>();
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<PasswordResetOtp> PasswordResetOtps => Set<PasswordResetOtp>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<EventLog>(entity =>
        {
            entity.ToTable("event_logs");

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.ActorId)
                .HasColumnName("actor_id");

            entity.Property(x => x.ActorRole)
                .HasColumnName("actor_role")
                .HasMaxLength(50);

            entity.Property(x => x.Action)
                .HasColumnName("action")
                .HasMaxLength(100)
                .IsRequired();

            entity.Property(x => x.Entity)
                .HasColumnName("entity")
                .HasMaxLength(100)
                .IsRequired();

            entity.Property(x => x.EntityId)
                .HasColumnName("entity_id")
                .HasMaxLength(128);

            entity.Property(x => x.MetadataJson)
                .HasColumnName("metadata_json")
                .HasColumnType("jsonb")
                .IsRequired();

            entity.Property(x => x.IpAddress)
                .HasColumnName("ip_address")
                .HasMaxLength(64);

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.HasIndex(x => x.CreatedAt)
                .IsDescending()
                .HasDatabaseName("ix_event_logs_created_at");

            entity.HasIndex(x => new { x.Entity, x.EntityId })
                .HasDatabaseName("ix_event_logs_entity_entity_id");
        });

        modelBuilder.Entity<User>(entity =>
        {
            entity.ToTable("users", table =>
            {
                table.HasCheckConstraint(
                    "ck_users_email_or_phone",
                    "email IS NOT NULL OR phone IS NOT NULL");
            });

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.Email)
                .HasColumnName("email")
                .HasMaxLength(256);

            entity.Property(x => x.Phone)
                .HasColumnName("phone")
                .HasMaxLength(32);

            entity.Property(x => x.PasswordHash)
                .HasColumnName("password_hash")
                .HasMaxLength(255)
                .IsRequired();

            entity.Property(x => x.FullName)
                .HasColumnName("full_name")
                .HasMaxLength(150)
                .IsRequired();

            entity.Property(x => x.Role)
                .HasColumnName("role")
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();

            entity.Property(x => x.IsLocked)
                .HasColumnName("is_locked")
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(x => x.LockedReason)
                .HasColumnName("locked_reason")
                .HasMaxLength(500);

            entity.Property(x => x.LockedAt)
                .HasColumnName("locked_at");

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.Property(x => x.UpdatedAt)
                .HasColumnName("updated_at")
                .IsRequired();

            entity.HasIndex(x => x.Email)
                .IsUnique()
                .HasFilter("email IS NOT NULL")
                .HasDatabaseName("ix_users_email");

            entity.HasIndex(x => x.Phone)
                .IsUnique()
                .HasFilter("phone IS NOT NULL")
                .HasDatabaseName("ix_users_phone");
        });

        modelBuilder.Entity<RefreshToken>(entity =>
        {
            entity.ToTable("refresh_tokens");

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.UserId)
                .HasColumnName("user_id")
                .IsRequired();

            entity.Property(x => x.TokenHash)
                .HasColumnName("token_hash")
                .HasMaxLength(128)
                .IsRequired();

            entity.Property(x => x.FamilyId)
                .HasColumnName("family_id")
                .IsRequired();

            entity.Property(x => x.ExpiresAt)
                .HasColumnName("expires_at")
                .IsRequired();

            entity.Property(x => x.RevokedAt)
                .HasColumnName("revoked_at");

            entity.Property(x => x.ReplacedByTokenId)
                .HasColumnName("replaced_by_token_id");

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.HasIndex(x => x.TokenHash)
                .IsUnique()
                .HasDatabaseName("ix_refresh_tokens_token_hash");

            entity.HasIndex(x => x.UserId)
                .HasDatabaseName("ix_refresh_tokens_user_id");

            entity.HasIndex(x => x.FamilyId)
                .HasDatabaseName("ix_refresh_tokens_family_id");

            entity.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PasswordResetOtp>(entity =>
        {
            entity.ToTable("password_reset_otps");

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.UserId)
                .HasColumnName("user_id")
                .IsRequired();

            entity.Property(x => x.OtpHash)
                .HasColumnName("otp_hash")
                .HasMaxLength(128)
                .IsRequired();

            entity.Property(x => x.ExpiresAt)
                .HasColumnName("expires_at")
                .IsRequired();

            entity.Property(x => x.AttemptCount)
                .HasColumnName("attempt_count")
                .HasDefaultValue(0)
                .IsRequired();

            entity.Property(x => x.UsedAt)
                .HasColumnName("used_at");

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.HasIndex(x => x.UserId)
                .HasDatabaseName("ix_password_reset_otps_user_id");

            entity.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
