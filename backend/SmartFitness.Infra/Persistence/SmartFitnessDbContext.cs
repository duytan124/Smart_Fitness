using SmartFitness.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace SmartFitness.Infra.Persistence;

public class SmartFitnessDbContext(DbContextOptions<SmartFitnessDbContext> options) : DbContext(options)
{
    public DbSet<EventLog> EventLogs => Set<EventLog>();
    public DbSet<User> Users => Set<User>();
    public DbSet<RefreshToken> RefreshTokens => Set<RefreshToken>();
    public DbSet<PasswordResetOtp> PasswordResetOtps => Set<PasswordResetOtp>();
    public DbSet<StaffProfile> StaffProfiles => Set<StaffProfile>();
    public DbSet<PtProfile> PtProfiles => Set<PtProfile>();
    public DbSet<MemberProfile> MemberProfiles => Set<MemberProfile>();
    public DbSet<BodyMeasurement> BodyMeasurements => Set<BodyMeasurement>();
    public DbSet<MemberInjury> MemberInjuries => Set<MemberInjury>();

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

        modelBuilder.Entity<StaffProfile>(entity =>
        {
            entity.ToTable("staff_profiles");

            entity.HasKey(x => x.UserId);

            entity.Property(x => x.UserId)
                .HasColumnName("user_id");

            entity.Property(x => x.EmployeeCode)
                .HasColumnName("employee_code")
                .HasMaxLength(32)
                .IsRequired();

            entity.Property(x => x.HiredAt)
                .HasColumnName("hired_at")
                .IsRequired();

            entity.Property(x => x.IsActive)
                .HasColumnName("is_active")
                .HasDefaultValue(true)
                .IsRequired();

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.Property(x => x.UpdatedAt)
                .HasColumnName("updated_at")
                .IsRequired();

            entity.HasIndex(x => x.EmployeeCode)
                .IsUnique()
                .HasDatabaseName("ix_staff_profiles_employee_code");

            entity.HasOne(x => x.User)
                .WithOne()
                .HasForeignKey<StaffProfile>(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PtProfile>(entity =>
        {
            entity.ToTable("pt_profiles", table =>
            {
                table.HasCheckConstraint("ck_pt_profiles_base_salary_non_negative", "base_salary_vnd >= 0");
                table.HasCheckConstraint("ck_pt_profiles_session_rate_non_negative", "session_rate_vnd >= 0");
                table.HasCheckConstraint(
                    "ck_pt_profiles_commission_range",
                    "commission_percent >= 0 AND commission_percent <= 30");
            });

            entity.HasKey(x => x.UserId);

            entity.Property(x => x.UserId)
                .HasColumnName("user_id");

            entity.Property(x => x.Tier)
                .HasColumnName("tier")
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();

            entity.Property(x => x.BaseSalaryVnd)
                .HasColumnName("base_salary_vnd")
                .HasPrecision(15, 2)
                .IsRequired();

            entity.Property(x => x.SessionRateVnd)
                .HasColumnName("session_rate_vnd")
                .HasPrecision(15, 2)
                .IsRequired();

            entity.Property(x => x.CommissionPercent)
                .HasColumnName("commission_percent")
                .HasPrecision(5, 2)
                .IsRequired();

            entity.Property(x => x.Bio)
                .HasColumnName("bio")
                .HasMaxLength(1000);

            entity.Property(x => x.IsActive)
                .HasColumnName("is_active")
                .HasDefaultValue(true)
                .IsRequired();

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.Property(x => x.UpdatedAt)
                .HasColumnName("updated_at")
                .IsRequired();

            entity.HasOne(x => x.User)
                .WithOne()
                .HasForeignKey<PtProfile>(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MemberProfile>(entity =>
        {
            entity.ToTable("member_profiles");

            entity.HasKey(x => x.UserId);

            entity.Property(x => x.UserId)
                .HasColumnName("user_id");

            entity.Property(x => x.DateOfBirth)
                .HasColumnName("date_of_birth");

            entity.Property(x => x.Gender)
                .HasColumnName("gender")
                .HasConversion<string>()
                .HasMaxLength(16);

            entity.Property(x => x.HeightCm)
                .HasColumnName("height_cm")
                .HasPrecision(5, 2);

            entity.Property(x => x.WeightKg)
                .HasColumnName("weight_kg")
                .HasPrecision(6, 2);

            entity.Property(x => x.ActivityLevel)
                .HasColumnName("activity_level")
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();

            entity.Property(x => x.Goal)
                .HasColumnName("goal")
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();

            entity.Property(x => x.HasActiveInjuryAlert)
                .HasColumnName("has_active_injury_alert")
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(x => x.UpdatedAt)
                .HasColumnName("updated_at")
                .IsRequired();

            entity.HasOne(x => x.User)
                .WithOne()
                .HasForeignKey<MemberProfile>(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<BodyMeasurement>(entity =>
        {
            entity.ToTable("body_measurements", table =>
            {
                table.HasCheckConstraint(
                    "ck_body_measurements_height_range",
                    "height_cm > 0 AND height_cm <= 260");
                table.HasCheckConstraint(
                    "ck_body_measurements_weight_range",
                    "weight_kg > 0 AND weight_kg <= 350");
            });

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.MemberId)
                .HasColumnName("member_id")
                .IsRequired();

            entity.Property(x => x.HeightCm)
                .HasColumnName("height_cm")
                .HasPrecision(5, 2)
                .IsRequired();

            entity.Property(x => x.WeightKg)
                .HasColumnName("weight_kg")
                .HasPrecision(6, 2)
                .IsRequired();

            entity.Property(x => x.Bmi)
                .HasColumnName("bmi")
                .HasPrecision(5, 1)
                .IsRequired();

            entity.Property(x => x.ReeKcal)
                .HasColumnName("ree_kcal")
                .HasPrecision(8, 2);

            entity.Property(x => x.TdeeKcal)
                .HasColumnName("tdee_kcal")
                .HasPrecision(8, 2);

            entity.Property(x => x.IsUnder18)
                .HasColumnName("is_under_18")
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(x => x.FormulaVersion)
                .HasColumnName("formula_version")
                .HasMaxLength(64)
                .IsRequired();

            entity.Property(x => x.MeasuredAt)
                .HasColumnName("measured_at")
                .IsRequired();

            entity.HasIndex(x => new { x.MemberId, x.MeasuredAt })
                .IsDescending(false, true)
                .HasDatabaseName("ix_body_measurements_member_id_measured_at");

            entity.HasOne(x => x.Member)
                .WithMany()
                .HasForeignKey(x => x.MemberId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MemberInjury>(entity =>
        {
            entity.ToTable("member_injuries");

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.MemberId)
                .HasColumnName("member_id")
                .IsRequired();

            entity.Property(x => x.InjuryCode)
                .HasColumnName("injury_code")
                .HasMaxLength(64)
                .IsRequired();

            entity.Property(x => x.Severity)
                .HasColumnName("severity")
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();

            entity.Property(x => x.Note)
                .HasColumnName("note")
                .HasMaxLength(500);

            entity.Property(x => x.IsActive)
                .HasColumnName("is_active")
                .HasDefaultValue(true)
                .IsRequired();

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.Property(x => x.UpdatedAt)
                .HasColumnName("updated_at")
                .IsRequired();

            entity.HasIndex(x => new { x.MemberId, x.IsActive })
                .HasDatabaseName("ix_member_injuries_member_id_is_active");

            entity.HasOne(x => x.Member)
                .WithMany()
                .HasForeignKey(x => x.MemberId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
