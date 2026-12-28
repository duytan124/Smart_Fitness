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
    public DbSet<MembershipPlan> MembershipPlans => Set<MembershipPlan>();
    public DbSet<PtPackage> PtPackages => Set<PtPackage>();
    public DbSet<Promotion> Promotions => Set<Promotion>();
    public DbSet<MemberVoucher> MemberVouchers => Set<MemberVoucher>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<FreezeRecord> FreezeRecords => Set<FreezeRecord>();
    public DbSet<PtReassignment> PtReassignments => Set<PtReassignment>();
    public DbSet<CheckinLog> CheckinLogs => Set<CheckinLog>();
    public DbSet<PtWeeklyAvailability> PtWeeklyAvailabilities => Set<PtWeeklyAvailability>();
    public DbSet<PtBlockedSlot> PtBlockedSlots => Set<PtBlockedSlot>();
    public DbSet<PtBooking> PtBookings => Set<PtBooking>();
    public DbSet<BookingStatusHistory> BookingStatusHistories => Set<BookingStatusHistory>();
    public DbSet<PayrollPeriod> PayrollPeriods => Set<PayrollPeriod>();
    public DbSet<PayrollLine> PayrollLines => Set<PayrollLine>();
    public DbSet<PtViolationLedger> PtViolationLedger => Set<PtViolationLedger>();
    public DbSet<GymEquipment> GymEquipments => Set<GymEquipment>();
    public DbSet<EquipmentMaintenanceLog> EquipmentMaintenanceLogs => Set<EquipmentMaintenanceLog>();
    public DbSet<Exercise> Exercises => Set<Exercise>();
    public DbSet<ExerciseContraindication> ExerciseContraindications => Set<ExerciseContraindication>();
    public DbSet<FoodItem> FoodItems => Set<FoodItem>();
    public DbSet<WorkoutPlan> WorkoutPlans => Set<WorkoutPlan>();
    public DbSet<WorkoutPlanItem> WorkoutPlanItems => Set<WorkoutPlanItem>();
    public DbSet<AiExtractUsage> AiExtractUsages => Set<AiExtractUsage>();
    public DbSet<WorkoutSession> WorkoutSessions => Set<WorkoutSession>();
    public DbSet<WorkoutSet> WorkoutSets => Set<WorkoutSet>();
    public DbSet<DailyNutritionTarget> DailyNutritionTargets => Set<DailyNutritionTarget>();
    public DbSet<DailyIntakeLog> DailyIntakeLogs => Set<DailyIntakeLog>();
    public DbSet<AiApiKey> AiApiKeys => Set<AiApiKey>();
    public DbSet<AiRoadmap> AiRoadmaps => Set<AiRoadmap>();
    public DbSet<AiRoadmapUsage> AiRoadmapUsages => Set<AiRoadmapUsage>();
    public DbSet<KnowledgeDoc> KnowledgeDocs => Set<KnowledgeDoc>();
    public DbSet<AiChatMessage> AiChatMessages => Set<AiChatMessage>();
    public DbSet<DirectChatThread> DirectChatThreads => Set<DirectChatThread>();
    public DbSet<DirectChatMessage> DirectChatMessages => Set<DirectChatMessage>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<PushSubscriptionRecord> PushSubscriptionRecords => Set<PushSubscriptionRecord>();
    public DbSet<RetentionDispatchLog> RetentionDispatchLogs => Set<RetentionDispatchLog>();
    public DbSet<ChurnRiskAssessment> ChurnRiskAssessments => Set<ChurnRiskAssessment>();
    public DbSet<MemberPwaPreference> MemberPwaPreferences => Set<MemberPwaPreference>();
    public DbSet<DailyWaterLog> DailyWaterLogs => Set<DailyWaterLog>();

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

        modelBuilder.Entity<MembershipPlan>(entity =>
        {
            entity.ToTable("membership_plans", table =>
            {
                table.HasCheckConstraint("ck_membership_plans_duration_days_positive", "duration_days > 0");
                table.HasCheckConstraint("ck_membership_plans_duration_months_non_negative", "duration_months >= 0");
                table.HasCheckConstraint("ck_membership_plans_price_non_negative", "price_vnd >= 0");
            });

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.Name)
                .HasColumnName("name")
                .HasMaxLength(150)
                .IsRequired();

            entity.Property(x => x.Description)
                .HasColumnName("description")
                .HasMaxLength(1000);

            entity.Property(x => x.DurationDays)
                .HasColumnName("duration_days")
                .IsRequired();

            entity.Property(x => x.DurationMonths)
                .HasColumnName("duration_months")
                .IsRequired();

            entity.Property(x => x.PriceVnd)
                .HasColumnName("price_vnd")
                .HasPrecision(15, 2)
                .IsRequired();

            entity.Property(x => x.IsDiscontinued)
                .HasColumnName("is_discontinued")
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(x => x.DiscontinuedAt)
                .HasColumnName("discontinued_at");

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.Property(x => x.UpdatedAt)
                .HasColumnName("updated_at")
                .IsRequired();

            entity.HasIndex(x => x.IsDiscontinued)
                .HasDatabaseName("ix_membership_plans_is_discontinued");
        });

        modelBuilder.Entity<PtPackage>(entity =>
        {
            entity.ToTable("pt_packages", table =>
            {
                table.HasCheckConstraint("ck_pt_packages_total_sessions_positive", "total_sessions > 0");
                table.HasCheckConstraint("ck_pt_packages_validity_days_positive", "validity_days > 0");
                table.HasCheckConstraint("ck_pt_packages_price_non_negative", "price_vnd >= 0");
                table.HasCheckConstraint(
                    "ck_pt_packages_commission_override_range",
                    "commission_percent_override IS NULL OR (commission_percent_override >= 0 AND commission_percent_override <= 30)");
            });

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.Name)
                .HasColumnName("name")
                .HasMaxLength(150)
                .IsRequired();

            entity.Property(x => x.Description)
                .HasColumnName("description")
                .HasMaxLength(1000);

            entity.Property(x => x.TotalSessions)
                .HasColumnName("total_sessions")
                .IsRequired();

            entity.Property(x => x.ValidityDays)
                .HasColumnName("validity_days")
                .IsRequired();

            entity.Property(x => x.PriceVnd)
                .HasColumnName("price_vnd")
                .HasPrecision(15, 2)
                .IsRequired();

            entity.Property(x => x.CommissionPercentOverride)
                .HasColumnName("commission_percent_override")
                .HasPrecision(5, 2);

            entity.Property(x => x.IsDiscontinued)
                .HasColumnName("is_discontinued")
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(x => x.DiscontinuedAt)
                .HasColumnName("discontinued_at");

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.Property(x => x.UpdatedAt)
                .HasColumnName("updated_at")
                .IsRequired();

            entity.HasIndex(x => x.IsDiscontinued)
                .HasDatabaseName("ix_pt_packages_is_discontinued");
        });

        modelBuilder.Entity<Promotion>(entity =>
        {
            entity.ToTable("promotions", table =>
            {
                table.HasCheckConstraint("ck_promotions_discount_value_positive", "discount_value > 0");
                table.HasCheckConstraint("ck_promotions_max_uses_positive", "max_uses IS NULL OR max_uses > 0");
                table.HasCheckConstraint("ck_promotions_used_count_non_negative", "used_count >= 0");
                table.HasCheckConstraint("ck_promotions_valid_window", "valid_to > valid_from");
            });

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.Code)
                .HasColumnName("code")
                .HasMaxLength(64)
                .IsRequired();

            entity.Property(x => x.Name)
                .HasColumnName("name")
                .HasMaxLength(150)
                .IsRequired();

            entity.Property(x => x.DiscountType)
                .HasColumnName("discount_type")
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();

            entity.Property(x => x.DiscountValue)
                .HasColumnName("discount_value")
                .HasPrecision(15, 2)
                .IsRequired();

            entity.Property(x => x.MaxUses)
                .HasColumnName("max_uses");

            entity.Property(x => x.UsedCount)
                .HasColumnName("used_count")
                .HasDefaultValue(0)
                .IsRequired();

            entity.Property(x => x.ValidFrom)
                .HasColumnName("valid_from")
                .IsRequired();

            entity.Property(x => x.ValidTo)
                .HasColumnName("valid_to")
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

            entity.HasIndex(x => x.Code)
                .IsUnique()
                .HasDatabaseName("ix_promotions_code");
        });

        modelBuilder.Entity<MemberVoucher>(entity =>
        {
            entity.ToTable("member_vouchers", table =>
            {
                table.HasCheckConstraint(
                    "ck_member_vouchers_used_consistency",
                    "used_at IS NULL OR is_used = true");
            });

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.PromotionId)
                .HasColumnName("promotion_id")
                .IsRequired();

            entity.Property(x => x.MemberId)
                .HasColumnName("member_id")
                .IsRequired();

            entity.Property(x => x.ReceivedAt)
                .HasColumnName("received_at")
                .IsRequired();

            entity.Property(x => x.IsUsed)
                .HasColumnName("is_used")
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(x => x.UsedAt)
                .HasColumnName("used_at");

            entity.Property(x => x.InvoiceId)
                .HasColumnName("invoice_id");

            entity.HasOne(x => x.Promotion)
                .WithMany()
                .HasForeignKey(x => x.PromotionId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Member)
                .WithMany()
                .HasForeignKey(x => x.MemberId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Invoice)
                .WithMany()
                .HasForeignKey(x => x.InvoiceId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasIndex(x => new { x.PromotionId, x.MemberId })
                .IsUnique()
                .HasDatabaseName("ux_member_vouchers_promotion_member");

            entity.HasIndex(x => new { x.MemberId, x.IsUsed, x.ReceivedAt })
                .IsDescending(false, false, true)
                .HasDatabaseName("ix_member_vouchers_member_status");
        });

        modelBuilder.Entity<Subscription>(entity =>
        {
            entity.ToTable("subscriptions", table =>
            {
                table.HasCheckConstraint("ck_subscriptions_end_after_start", "end_at > start_at");
                table.HasCheckConstraint("ck_subscriptions_used_sessions_non_negative", "used_sessions >= 0");
                table.HasCheckConstraint("ck_subscriptions_held_sessions_non_negative", "held_sessions >= 0");
                table.HasCheckConstraint(
                    "ck_subscriptions_commission_rate_range",
                    "commission_rate_snapshot >= 0 AND commission_rate_snapshot <= 30");
                table.HasCheckConstraint(
                    "ck_subscriptions_duration_months_non_negative",
                    "duration_months_snapshot >= 0");
            });

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.MemberId)
                .HasColumnName("member_id")
                .IsRequired();

            entity.Property(x => x.Kind)
                .HasColumnName("kind")
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();

            entity.Property(x => x.MembershipPlanId)
                .HasColumnName("membership_plan_id");

            entity.Property(x => x.PtPackageId)
                .HasColumnName("pt_package_id");

            entity.Property(x => x.InvoiceId)
                .HasColumnName("invoice_id");

            entity.Property(x => x.Status)
                .HasColumnName("status")
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();

            entity.Property(x => x.StartAt)
                .HasColumnName("start_at")
                .IsRequired();

            entity.Property(x => x.EndAt)
                .HasColumnName("end_at")
                .IsRequired();

            entity.Property(x => x.TotalSessions)
                .HasColumnName("total_sessions");

            entity.Property(x => x.UsedSessions)
                .HasColumnName("used_sessions")
                .HasDefaultValue(0)
                .IsRequired();

            entity.Property(x => x.HeldSessions)
                .HasColumnName("held_sessions")
                .HasDefaultValue(0)
                .IsRequired();

            entity.Property(x => x.AssignedPtId)
                .HasColumnName("assigned_pt_id");

            entity.Property(x => x.SellerPtId)
                .HasColumnName("seller_pt_id");

            entity.Property(x => x.CommissionRateSnapshot)
                .HasColumnName("commission_rate_snapshot")
                .HasPrecision(5, 2)
                .IsRequired();

            entity.Property(x => x.FreezeUsed)
                .HasColumnName("freeze_used")
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(x => x.FrozenAt)
                .HasColumnName("frozen_at");

            entity.Property(x => x.DurationMonthsSnapshot)
                .HasColumnName("duration_months_snapshot")
                .HasDefaultValue(0)
                .IsRequired();

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.Property(x => x.UpdatedAt)
                .HasColumnName("updated_at")
                .IsRequired();

            entity.HasIndex(x => new { x.MemberId, x.Kind, x.Status })
                .HasDatabaseName("ix_subscriptions_member_id_kind_status");

            entity.HasIndex(x => x.EndAt)
                .HasDatabaseName("ix_subscriptions_end_at");

            entity.HasIndex(x => x.AssignedPtId)
                .HasDatabaseName("ix_subscriptions_assigned_pt_id");

            entity.HasOne(x => x.Member)
                .WithMany()
                .HasForeignKey(x => x.MemberId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.MembershipPlan)
                .WithMany()
                .HasForeignKey(x => x.MembershipPlanId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.PtPackage)
                .WithMany()
                .HasForeignKey(x => x.PtPackageId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Invoice>(entity =>
        {
            entity.ToTable("invoices", table =>
            {
                table.HasCheckConstraint("ck_invoices_original_amount_non_negative", "original_amount_vnd >= 0");
                table.HasCheckConstraint("ck_invoices_discount_amount_non_negative", "discount_amount_vnd >= 0");
                table.HasCheckConstraint("ck_invoices_final_amount_non_negative", "final_amount_vnd >= 0");
                table.HasCheckConstraint("ck_invoices_query_dr_attempts_non_negative", "query_dr_attempts >= 0");
            });

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.MemberId)
                .HasColumnName("member_id")
                .IsRequired();

            entity.Property(x => x.PlanKind)
                .HasColumnName("plan_kind")
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();

            entity.Property(x => x.MembershipPlanId)
                .HasColumnName("membership_plan_id");

            entity.Property(x => x.PtPackageId)
                .HasColumnName("pt_package_id");

            entity.Property(x => x.AssignedPtId)
                .HasColumnName("assigned_pt_id");

            entity.Property(x => x.SellerPtId)
                .HasColumnName("seller_pt_id");

            entity.Property(x => x.PromotionId)
                .HasColumnName("promotion_id");

            entity.Property(x => x.OriginalAmountVnd)
                .HasColumnName("original_amount_vnd")
                .HasPrecision(15, 2)
                .IsRequired();

            entity.Property(x => x.DiscountAmountVnd)
                .HasColumnName("discount_amount_vnd")
                .HasPrecision(15, 2)
                .IsRequired();

            entity.Property(x => x.FinalAmountVnd)
                .HasColumnName("final_amount_vnd")
                .HasPrecision(15, 2)
                .IsRequired();

            entity.Property(x => x.PaymentMethod)
                .HasColumnName("payment_method")
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();

            entity.Property(x => x.Status)
                .HasColumnName("status")
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();

            entity.Property(x => x.VnpTxnRef)
                .HasColumnName("vnp_txn_ref")
                .HasMaxLength(64)
                .IsRequired();

            entity.Property(x => x.VnpTransactionNo)
                .HasColumnName("vnp_transaction_no")
                .HasMaxLength(64);

            entity.Property(x => x.VnpResponseCode)
                .HasColumnName("vnp_response_code")
                .HasMaxLength(16);

            entity.Property(x => x.StaffId)
                .HasColumnName("staff_id");

            entity.Property(x => x.QueryDrAttempts)
                .HasColumnName("query_dr_attempts")
                .HasDefaultValue(0)
                .IsRequired();

            entity.Property(x => x.LastQueryDrAt)
                .HasColumnName("last_query_dr_at");

            entity.Property(x => x.PaidAt)
                .HasColumnName("paid_at");

            entity.Property(x => x.ExpiresAt)
                .HasColumnName("expires_at")
                .IsRequired();

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.Property(x => x.UpdatedAt)
                .HasColumnName("updated_at")
                .IsRequired();

            entity.HasIndex(x => x.VnpTxnRef)
                .IsUnique()
                .HasDatabaseName("ix_invoices_vnp_txn_ref");

            entity.HasIndex(x => new { x.MemberId, x.CreatedAt })
                .IsDescending(false, true)
                .HasDatabaseName("ix_invoices_member_id_created_at");

            entity.HasIndex(x => new { x.Status, x.ExpiresAt })
                .HasDatabaseName("ix_invoices_status_expires_at");

            entity.HasOne(x => x.Member)
                .WithMany()
                .HasForeignKey(x => x.MemberId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.MembershipPlan)
                .WithMany()
                .HasForeignKey(x => x.MembershipPlanId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.PtPackage)
                .WithMany()
                .HasForeignKey(x => x.PtPackageId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Promotion)
                .WithMany()
                .HasForeignKey(x => x.PromotionId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<FreezeRecord>(entity =>
        {
            entity.ToTable("freeze_records", table =>
            {
                table.HasCheckConstraint(
                    "ck_freeze_records_end_on_or_after_start",
                    "end_date >= start_date");
                table.HasCheckConstraint(
                    "ck_freeze_records_actual_days_range",
                    "actual_days >= 0 AND actual_days <= 30");
            });

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.SubscriptionId)
                .HasColumnName("subscription_id")
                .IsRequired();

            entity.Property(x => x.RequestedByUserId)
                .HasColumnName("requested_by_user_id")
                .IsRequired();

            entity.Property(x => x.StartDate)
                .HasColumnName("start_date")
                .IsRequired();

            entity.Property(x => x.EndDate)
                .HasColumnName("end_date")
                .IsRequired();

            entity.Property(x => x.ActualDays)
                .HasColumnName("actual_days")
                .IsRequired();

            entity.Property(x => x.Reason)
                .HasColumnName("reason")
                .HasMaxLength(500);

            entity.Property(x => x.Status)
                .HasColumnName("status")
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();

            entity.Property(x => x.UnfrozenAt)
                .HasColumnName("unfrozen_at");

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.Property(x => x.UpdatedAt)
                .HasColumnName("updated_at")
                .IsRequired();

            entity.HasIndex(x => new { x.SubscriptionId, x.Status })
                .HasDatabaseName("ix_freeze_records_subscription_id_status");

            entity.HasOne(x => x.Subscription)
                .WithMany()
                .HasForeignKey(x => x.SubscriptionId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PtReassignment>(entity =>
        {
            entity.ToTable("pt_reassignments");

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.SubscriptionId)
                .HasColumnName("subscription_id")
                .IsRequired();

            entity.Property(x => x.OldPtId)
                .HasColumnName("old_pt_id")
                .IsRequired();

            entity.Property(x => x.NewPtId)
                .HasColumnName("new_pt_id")
                .IsRequired();

            entity.Property(x => x.EffectiveAt)
                .HasColumnName("effective_at")
                .IsRequired();

            entity.Property(x => x.Reason)
                .HasColumnName("reason")
                .HasMaxLength(500)
                .IsRequired();

            entity.Property(x => x.ActorId)
                .HasColumnName("actor_id")
                .IsRequired();

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.HasIndex(x => x.SubscriptionId)
                .HasDatabaseName("ix_pt_reassignments_subscription_id");

            entity.HasIndex(x => x.EffectiveAt)
                .IsDescending()
                .HasDatabaseName("ix_pt_reassignments_effective_at");

            entity.HasOne(x => x.Subscription)
                .WithMany()
                .HasForeignKey(x => x.SubscriptionId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<CheckinLog>(entity =>
        {
            entity.ToTable("checkin_logs");

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.MemberId)
                .HasColumnName("member_id")
                .IsRequired();

            entity.Property(x => x.Method)
                .HasColumnName("method")
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();

            entity.Property(x => x.StaffId)
                .HasColumnName("staff_id");

            entity.Property(x => x.Status)
                .HasColumnName("status")
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();

            entity.Property(x => x.RejectReason)
                .HasColumnName("reject_reason")
                .HasMaxLength(256);

            entity.Property(x => x.IsFirstCheckinToday)
                .HasColumnName("is_first_checkin_today")
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(x => x.VietnamDate)
                .HasColumnName("vietnam_date")
                .IsRequired();

            entity.Property(x => x.CheckedInAt)
                .HasColumnName("checked_in_at")
                .IsRequired();

            entity.HasIndex(x => new { x.MemberId, x.CheckedInAt })
                .IsDescending(false, true)
                .HasDatabaseName("ix_checkin_logs_member_id_checked_in_at");

            entity.HasIndex(x => new { x.MemberId, x.VietnamDate })
                .HasDatabaseName("ix_checkin_logs_member_id_vietnam_date");

            entity.HasIndex(x => x.CheckedInAt)
                .IsDescending()
                .HasDatabaseName("ix_checkin_logs_checked_in_at");

            entity.HasOne(x => x.Member)
                .WithMany()
                .HasForeignKey(x => x.MemberId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Staff)
                .WithMany()
                .HasForeignKey(x => x.StaffId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<PtWeeklyAvailability>(entity =>
        {
            entity.ToTable("pt_weekly_availabilities", table =>
            {
                table.HasCheckConstraint(
                    "ck_pt_weekly_availabilities_day_of_week",
                    "day_of_week >= 0 AND day_of_week <= 6");
                table.HasCheckConstraint(
                    "ck_pt_weekly_availabilities_end_after_start",
                    "end_time > start_time");
            });

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.PtId)
                .HasColumnName("pt_id")
                .IsRequired();

            entity.Property(x => x.DayOfWeek)
                .HasColumnName("day_of_week")
                .IsRequired();

            entity.Property(x => x.StartTime)
                .HasColumnName("start_time")
                .IsRequired();

            entity.Property(x => x.EndTime)
                .HasColumnName("end_time")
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

            entity.HasIndex(x => new { x.PtId, x.DayOfWeek })
                .HasDatabaseName("ix_pt_weekly_availabilities_pt_id_day_of_week");

            entity.HasOne(x => x.Pt)
                .WithMany()
                .HasForeignKey(x => x.PtId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PtBlockedSlot>(entity =>
        {
            entity.ToTable("pt_blocked_slots", table =>
            {
                table.HasCheckConstraint(
                    "ck_pt_blocked_slots_end_after_start",
                    "end_at > start_at");
            });

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.PtId)
                .HasColumnName("pt_id")
                .IsRequired();

            entity.Property(x => x.StartAt)
                .HasColumnName("start_at")
                .IsRequired();

            entity.Property(x => x.EndAt)
                .HasColumnName("end_at")
                .IsRequired();

            entity.Property(x => x.Reason)
                .HasColumnName("reason")
                .HasMaxLength(256);

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.HasIndex(x => new { x.PtId, x.StartAt })
                .HasDatabaseName("ix_pt_blocked_slots_pt_id_start_at");

            entity.HasOne(x => x.Pt)
                .WithMany()
                .HasForeignKey(x => x.PtId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PtBooking>(entity =>
        {
            entity.ToTable("pt_bookings", table =>
            {
                table.HasCheckConstraint(
                    "ck_pt_bookings_end_after_start",
                    "end_at > start_at");
                table.HasCheckConstraint(
                    "ck_pt_bookings_session_rate_non_negative",
                    "session_rate_snapshot_vnd >= 0");
            });

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.MemberId)
                .HasColumnName("member_id")
                .IsRequired();

            entity.Property(x => x.PtId)
                .HasColumnName("pt_id")
                .IsRequired();

            entity.Property(x => x.SubscriptionId)
                .HasColumnName("subscription_id")
                .IsRequired();

            entity.Property(x => x.StartAt)
                .HasColumnName("start_at")
                .IsRequired();

            entity.Property(x => x.EndAt)
                .HasColumnName("end_at")
                .IsRequired();

            entity.Property(x => x.Status)
                .HasColumnName("status")
                .HasConversion<string>()
                .HasMaxLength(40)
                .IsRequired();

            entity.Property(x => x.SessionRateSnapshotVnd)
                .HasColumnName("session_rate_snapshot_vnd")
                .HasPrecision(15, 2)
                .IsRequired();

            entity.Property(x => x.HoldSessionActive)
                .HasColumnName("hold_session_active")
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(x => x.CancelReason)
                .HasColumnName("cancel_reason")
                .HasMaxLength(500);

            entity.Property(x => x.CancelledByUserId)
                .HasColumnName("cancelled_by_user_id");

            entity.Property(x => x.PtCompletedAt)
                .HasColumnName("pt_completed_at");

            entity.Property(x => x.MemberConfirmDeadlineAt)
                .HasColumnName("member_confirm_deadline_at");

            entity.Property(x => x.DisputeReason)
                .HasColumnName("dispute_reason")
                .HasMaxLength(500);

            entity.Property(x => x.DisputeDeadlineAt)
                .HasColumnName("dispute_deadline_at");

            entity.Property(x => x.AdminResolutionNote)
                .HasColumnName("admin_resolution_note")
                .HasMaxLength(500);

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.Property(x => x.UpdatedAt)
                .HasColumnName("updated_at")
                .IsRequired();

            entity.HasIndex(x => new { x.PtId, x.StartAt })
                .HasDatabaseName("ix_pt_bookings_pt_id_start_at");

            entity.HasIndex(x => new { x.MemberId, x.StartAt })
                .HasDatabaseName("ix_pt_bookings_member_id_start_at");

            entity.HasIndex(x => new { x.Status, x.StartAt })
                .HasDatabaseName("ix_pt_bookings_status_start_at");

            entity.HasOne(x => x.Member)
                .WithMany()
                .HasForeignKey(x => x.MemberId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Pt)
                .WithMany()
                .HasForeignKey(x => x.PtId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Subscription)
                .WithMany()
                .HasForeignKey(x => x.SubscriptionId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<BookingStatusHistory>(entity =>
        {
            entity.ToTable("booking_status_history");

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.BookingId)
                .HasColumnName("booking_id")
                .IsRequired();

            entity.Property(x => x.FromStatus)
                .HasColumnName("from_status")
                .HasConversion<string>()
                .HasMaxLength(40);

            entity.Property(x => x.ToStatus)
                .HasColumnName("to_status")
                .HasConversion<string>()
                .HasMaxLength(40)
                .IsRequired();

            entity.Property(x => x.ActorId)
                .HasColumnName("actor_id");

            entity.Property(x => x.Note)
                .HasColumnName("note")
                .HasMaxLength(500);

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.HasIndex(x => new { x.BookingId, x.CreatedAt })
                .HasDatabaseName("ix_booking_status_history_booking_id_created_at");

            entity.HasOne(x => x.Booking)
                .WithMany()
                .HasForeignKey(x => x.BookingId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PayrollPeriod>(entity =>
        {
            entity.ToTable("payroll_periods", table =>
            {
                table.HasCheckConstraint(
                    "ck_payroll_periods_base_salary_non_negative",
                    "base_salary_vnd >= 0");
                table.HasCheckConstraint(
                    "ck_payroll_periods_payable_sessions_non_negative",
                    "payable_sessions_count >= 0");
                table.HasCheckConstraint(
                    "ck_payroll_periods_session_pay_non_negative",
                    "session_pay_vnd >= 0");
                table.HasCheckConstraint(
                    "ck_payroll_periods_commission_non_negative",
                    "commission_vnd >= 0");
            });

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.PtId)
                .HasColumnName("pt_id")
                .IsRequired();

            entity.Property(x => x.YearMonth)
                .HasColumnName("year_month")
                .HasMaxLength(7)
                .IsRequired();

            entity.Property(x => x.BaseSalaryVnd)
                .HasColumnName("base_salary_vnd")
                .HasPrecision(15, 2)
                .IsRequired();

            entity.Property(x => x.PayableSessionsCount)
                .HasColumnName("payable_sessions_count")
                .IsRequired();

            entity.Property(x => x.SessionPayVnd)
                .HasColumnName("session_pay_vnd")
                .HasPrecision(15, 2)
                .IsRequired();

            entity.Property(x => x.CommissionVnd)
                .HasColumnName("commission_vnd")
                .HasPrecision(15, 2)
                .IsRequired();

            entity.Property(x => x.AdjustmentVnd)
                .HasColumnName("adjustment_vnd")
                .HasPrecision(15, 2)
                .IsRequired();

            entity.Property(x => x.TotalVnd)
                .HasColumnName("total_vnd")
                .HasPrecision(15, 2)
                .IsRequired();

            entity.Property(x => x.Status)
                .HasColumnName("status")
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();

            entity.Property(x => x.LockedAt)
                .HasColumnName("locked_at");

            entity.Property(x => x.LockedByUserId)
                .HasColumnName("locked_by_user_id");

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.Property(x => x.UpdatedAt)
                .HasColumnName("updated_at")
                .IsRequired();

            entity.HasIndex(x => new { x.PtId, x.YearMonth })
                .IsUnique()
                .HasDatabaseName("ix_payroll_periods_pt_id_year_month");

            entity.HasOne(x => x.Pt)
                .WithMany()
                .HasForeignKey(x => x.PtId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<PayrollLine>(entity =>
        {
            entity.ToTable("payroll_lines");

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.PayrollPeriodId)
                .HasColumnName("payroll_period_id")
                .IsRequired();

            entity.Property(x => x.Kind)
                .HasColumnName("kind")
                .HasConversion<string>()
                .HasMaxLength(24)
                .IsRequired();

            entity.Property(x => x.BookingId)
                .HasColumnName("booking_id");

            entity.Property(x => x.InvoiceId)
                .HasColumnName("invoice_id");

            entity.Property(x => x.AmountVnd)
                .HasColumnName("amount_vnd")
                .HasPrecision(15, 2)
                .IsRequired();

            entity.Property(x => x.Description)
                .HasColumnName("description")
                .HasMaxLength(500)
                .IsRequired();

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.HasIndex(x => x.PayrollPeriodId)
                .HasDatabaseName("ix_payroll_lines_payroll_period_id");

            entity.HasOne(x => x.PayrollPeriod)
                .WithMany(p => p.Lines)
                .HasForeignKey(x => x.PayrollPeriodId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PtViolationLedger>(entity =>
        {
            entity.ToTable("pt_violation_ledger", table =>
            {
                table.HasCheckConstraint(
                    "ck_pt_violation_ledger_points_positive",
                    "points > 0");
            });

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.PtId)
                .HasColumnName("pt_id")
                .IsRequired();

            entity.Property(x => x.BookingId)
                .HasColumnName("booking_id");

            entity.Property(x => x.ViolationType)
                .HasColumnName("violation_type")
                .HasConversion<string>()
                .HasMaxLength(24)
                .IsRequired();

            entity.Property(x => x.Points)
                .HasColumnName("points")
                .HasPrecision(5, 2)
                .IsRequired();

            entity.Property(x => x.Reason)
                .HasColumnName("reason")
                .HasMaxLength(500)
                .IsRequired();

            entity.Property(x => x.Explanation)
                .HasColumnName("explanation")
                .HasMaxLength(1000);

            entity.Property(x => x.ExplanationSubmittedAt)
                .HasColumnName("explanation_submitted_at");

            entity.Property(x => x.ExplanationDeadlineAt)
                .HasColumnName("explanation_deadline_at")
                .IsRequired();

            entity.Property(x => x.WaivedByUserId)
                .HasColumnName("waived_by_user_id");

            entity.Property(x => x.WaiveReason)
                .HasColumnName("waive_reason")
                .HasMaxLength(500);

            entity.Property(x => x.WaivedAt)
                .HasColumnName("waived_at");

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.HasIndex(x => new { x.PtId, x.CreatedAt })
                .IsDescending(false, true)
                .HasDatabaseName("ix_pt_violation_ledger_pt_id_created_at");

            entity.HasOne(x => x.Pt)
                .WithMany()
                .HasForeignKey(x => x.PtId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.WaivedByUser)
                .WithMany()
                .HasForeignKey(x => x.WaivedByUserId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<GymEquipment>(entity =>
        {
            entity.ToTable("gym_equipment", table =>
            {
                table.HasCheckConstraint(
                    "ck_gym_equipment_status_valid",
                    "status IN ('Available', 'Maintenance', 'Broken', 'Decommissioned')");
            });

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.Code)
                .HasColumnName("code")
                .HasMaxLength(32)
                .IsRequired();

            entity.Property(x => x.Name)
                .HasColumnName("name")
                .HasMaxLength(150)
                .IsRequired();

            entity.Property(x => x.Zone)
                .HasColumnName("zone")
                .HasMaxLength(100)
                .IsRequired();

            entity.Property(x => x.Description)
                .HasColumnName("description")
                .HasMaxLength(1000);

            entity.Property(x => x.Status)
                .HasColumnName("status")
                .HasConversion<string>()
                .HasMaxLength(24)
                .IsRequired();

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.Property(x => x.UpdatedAt)
                .HasColumnName("updated_at")
                .IsRequired();

            entity.HasIndex(x => x.Code)
                .IsUnique()
                .HasDatabaseName("ix_gym_equipment_code");

            entity.HasIndex(x => x.Status)
                .HasDatabaseName("ix_gym_equipment_status");

            entity.HasIndex(x => x.Zone)
                .HasDatabaseName("ix_gym_equipment_zone");
        });

        modelBuilder.Entity<EquipmentMaintenanceLog>(entity =>
        {
            entity.ToTable("equipment_maintenance_logs", table =>
            {
                table.HasCheckConstraint(
                    "ck_equipment_maintenance_logs_status_before_valid",
                    "status_before IN ('Available', 'Maintenance', 'Broken', 'Decommissioned')");
                table.HasCheckConstraint(
                    "ck_equipment_maintenance_logs_status_after_valid",
                    "status_after IN ('Available', 'Maintenance', 'Broken', 'Decommissioned')");
            });

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.EquipmentId)
                .HasColumnName("equipment_id")
                .IsRequired();

            entity.Property(x => x.StatusBefore)
                .HasColumnName("status_before")
                .HasConversion<string>()
                .HasMaxLength(24)
                .IsRequired();

            entity.Property(x => x.StatusAfter)
                .HasColumnName("status_after")
                .HasConversion<string>()
                .HasMaxLength(24)
                .IsRequired();

            entity.Property(x => x.Note)
                .HasColumnName("note")
                .HasMaxLength(1000)
                .IsRequired();

            entity.Property(x => x.ActorId)
                .HasColumnName("actor_id")
                .IsRequired();

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.HasIndex(x => new { x.EquipmentId, x.CreatedAt })
                .IsDescending(false, true)
                .HasDatabaseName("ix_equipment_maintenance_logs_equipment_id_created_at");

            entity.HasOne(x => x.Equipment)
                .WithMany(e => e.MaintenanceLogs)
                .HasForeignKey(x => x.EquipmentId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Exercise>(entity =>
        {
            entity.ToTable("exercises", table =>
            {
                table.HasCheckConstraint(
                    "ck_exercises_primary_muscle_valid",
                    "primary_muscle IN ('Chest', 'Back', 'Legs', 'Shoulders', 'Arms', 'Core', 'Cardio', 'FullBody')");
                table.HasCheckConstraint(
                    "ck_exercises_difficulty_valid",
                    "difficulty IN ('Beginner', 'Intermediate', 'Advanced')");
            });

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.Code)
                .HasColumnName("code")
                .HasMaxLength(48)
                .IsRequired();

            entity.Property(x => x.Name)
                .HasColumnName("name")
                .HasMaxLength(150)
                .IsRequired();

            entity.Property(x => x.EquipmentId)
                .HasColumnName("equipment_id");

            entity.Property(x => x.PrimaryMuscle)
                .HasColumnName("primary_muscle")
                .HasConversion<string>()
                .HasMaxLength(24)
                .IsRequired();

            entity.Property(x => x.SecondaryMusclesJson)
                .HasColumnName("secondary_muscles_json")
                .HasColumnType("jsonb")
                .HasDefaultValue("[]")
                .IsRequired();

            entity.Property(x => x.Difficulty)
                .HasColumnName("difficulty")
                .HasConversion<string>()
                .HasMaxLength(24)
                .IsRequired();

            entity.Property(x => x.SetupGuide)
                .HasColumnName("setup_guide")
                .HasMaxLength(2000)
                .IsRequired();

            entity.Property(x => x.VideoUrl)
                .HasColumnName("video_url")
                .HasMaxLength(500);

            entity.Property(x => x.ThumbnailUrl)
                .HasColumnName("thumbnail_url")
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

            entity.HasIndex(x => x.Code)
                .IsUnique()
                .HasDatabaseName("ix_exercises_code");

            entity.HasIndex(x => x.PrimaryMuscle)
                .HasDatabaseName("ix_exercises_primary_muscle");

            entity.HasIndex(x => x.EquipmentId)
                .HasDatabaseName("ix_exercises_equipment_id");

            entity.HasOne(x => x.Equipment)
                .WithMany()
                .HasForeignKey(x => x.EquipmentId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<ExerciseContraindication>(entity =>
        {
            entity.ToTable("exercise_contraindications");

            entity.HasKey(x => new { x.ExerciseId, x.InjuryCode });

            entity.Property(x => x.ExerciseId)
                .HasColumnName("exercise_id");

            entity.Property(x => x.InjuryCode)
                .HasColumnName("injury_code")
                .HasMaxLength(64)
                .IsRequired();

            entity.HasOne(x => x.Exercise)
                .WithMany(e => e.Contraindications)
                .HasForeignKey(x => x.ExerciseId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<FoodItem>(entity =>
        {
            entity.ToTable("food_items", table =>
            {
                table.HasCheckConstraint(
                    "ck_food_items_macros_non_negative",
                    "calories >= 0 AND protein_g >= 0 AND carb_g >= 0 AND fat_g >= 0");
            });

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.Code)
                .HasColumnName("code")
                .HasMaxLength(48)
                .IsRequired();

            entity.Property(x => x.Name)
                .HasColumnName("name")
                .HasMaxLength(150)
                .IsRequired();

            entity.Property(x => x.ServingUnit)
                .HasColumnName("serving_unit")
                .HasMaxLength(64)
                .IsRequired();

            entity.Property(x => x.Calories)
                .HasColumnName("calories")
                .HasPrecision(8, 2)
                .IsRequired();

            entity.Property(x => x.ProteinG)
                .HasColumnName("protein_g")
                .HasPrecision(7, 2)
                .IsRequired();

            entity.Property(x => x.CarbG)
                .HasColumnName("carb_g")
                .HasPrecision(7, 2)
                .IsRequired();

            entity.Property(x => x.FatG)
                .HasColumnName("fat_g")
                .HasPrecision(7, 2)
                .IsRequired();

            entity.Property(x => x.MealTagsJson)
                .HasColumnName("meal_tags_json")
                .HasColumnType("jsonb")
                .HasDefaultValue("[]")
                .IsRequired();

            entity.Property(x => x.IsSnackAllowed)
                .HasColumnName("is_snack_allowed")
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(x => x.ImageUrl)
                .HasColumnName("image_url")
                .HasMaxLength(500);

            entity.Property(x => x.IsActive)
                .HasColumnName("is_active")
                .HasDefaultValue(true)
                .IsRequired();

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.HasIndex(x => x.Code)
                .IsUnique()
                .HasDatabaseName("ix_food_items_code");

            entity.HasIndex(x => x.IsSnackAllowed)
                .HasDatabaseName("ix_food_items_is_snack_allowed");
        });

        modelBuilder.Entity<WorkoutPlan>(entity =>
        {
            entity.ToTable("workout_plans");

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.MemberId)
                .HasColumnName("member_id")
                .IsRequired();

            entity.Property(x => x.PtId)
                .HasColumnName("pt_id")
                .IsRequired();

            entity.Property(x => x.Title)
                .HasColumnName("title")
                .HasMaxLength(150)
                .IsRequired();

            entity.Property(x => x.Description)
                .HasColumnName("description")
                .HasMaxLength(1000);

            entity.Property(x => x.Source)
                .HasColumnName("source")
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();

            entity.Property(x => x.Status)
                .HasColumnName("status")
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();

            entity.Property(x => x.ReviewedByPt)
                .HasColumnName("reviewed_by_pt")
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(x => x.ReviewedAt)
                .HasColumnName("reviewed_at");

            entity.Property(x => x.IsActive)
                .HasColumnName("is_active")
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.Property(x => x.UpdatedAt)
                .HasColumnName("updated_at")
                .IsRequired();

            entity.HasIndex(x => new { x.MemberId, x.IsActive })
                .HasDatabaseName("ix_workout_plans_member_id_is_active");

            entity.HasIndex(x => new { x.PtId, x.CreatedAt })
                .IsDescending(false, true)
                .HasDatabaseName("ix_workout_plans_pt_id_created_at");

            entity.HasOne(x => x.Member)
                .WithMany()
                .HasForeignKey(x => x.MemberId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Pt)
                .WithMany()
                .HasForeignKey(x => x.PtId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<WorkoutPlanItem>(entity =>
        {
            entity.ToTable("workout_plan_items", table =>
            {
                table.HasCheckConstraint("ck_workout_plan_items_day_index_positive", "day_index >= 1");
                table.HasCheckConstraint("ck_workout_plan_items_order_index_positive", "order_index >= 1");
                table.HasCheckConstraint("ck_workout_plan_items_sets_positive", "sets >= 1");
                table.HasCheckConstraint("ck_workout_plan_items_rest_non_negative", "rest_seconds >= 0");
            });

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.PlanId)
                .HasColumnName("plan_id")
                .IsRequired();

            entity.Property(x => x.DayIndex)
                .HasColumnName("day_index")
                .IsRequired();

            entity.Property(x => x.OrderIndex)
                .HasColumnName("order_index")
                .IsRequired();

            entity.Property(x => x.ExerciseId)
                .HasColumnName("exercise_id");

            entity.Property(x => x.DisplayName)
                .HasColumnName("display_name")
                .HasMaxLength(150)
                .IsRequired();

            entity.Property(x => x.Sets)
                .HasColumnName("sets")
                .IsRequired();

            entity.Property(x => x.Reps)
                .HasColumnName("reps")
                .HasMaxLength(32)
                .IsRequired();

            entity.Property(x => x.RestSeconds)
                .HasColumnName("rest_seconds")
                .IsRequired();

            entity.Property(x => x.Note)
                .HasColumnName("note")
                .HasMaxLength(500);

            entity.HasIndex(x => new { x.PlanId, x.DayIndex, x.OrderIndex })
                .HasDatabaseName("ix_workout_plan_items_plan_day_order");

            entity.HasOne(x => x.Plan)
                .WithMany(p => p.Items)
                .HasForeignKey(x => x.PlanId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Exercise)
                .WithMany()
                .HasForeignKey(x => x.ExerciseId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<AiExtractUsage>(entity =>
        {
            entity.ToTable("ai_extract_usage", table =>
            {
                table.HasCheckConstraint("ck_ai_extract_usage_count_non_negative", "count >= 0");
            });

            entity.HasKey(x => new { x.PtId, x.UsageDate });

            entity.Property(x => x.PtId)
                .HasColumnName("pt_id");

            entity.Property(x => x.UsageDate)
                .HasColumnName("usage_date");

            entity.Property(x => x.Count)
                .HasColumnName("count")
                .HasDefaultValue(0)
                .IsRequired();

            entity.HasOne(x => x.Pt)
                .WithMany()
                .HasForeignKey(x => x.PtId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<WorkoutSession>(entity =>
        {
            entity.ToTable("workout_sessions");

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.MemberId)
                .HasColumnName("member_id")
                .IsRequired();

            entity.Property(x => x.PlanId)
                .HasColumnName("plan_id");

            entity.Property(x => x.BookingId)
                .HasColumnName("booking_id");

            entity.Property(x => x.StartedAt)
                .HasColumnName("started_at")
                .IsRequired();

            entity.Property(x => x.FinishedAt)
                .HasColumnName("finished_at");

            entity.Property(x => x.VietnamDate)
                .HasColumnName("vietnam_date")
                .IsRequired();

            entity.Property(x => x.Note)
                .HasColumnName("note")
                .HasMaxLength(500);

            entity.Property(x => x.PlannedExercisesJson)
                .HasColumnName("planned_exercises_json")
                .HasColumnType("jsonb")
                .HasDefaultValue("[]")
                .IsRequired();

            entity.Property(x => x.PlannedExerciseCount)
                .HasColumnName("planned_exercise_count")
                .HasDefaultValue(0)
                .IsRequired();

            entity.Property(x => x.IsDailyPlanCompleted)
                .HasColumnName("is_daily_plan_completed")
                .HasDefaultValue(false)
                .IsRequired();

            entity.HasIndex(x => new { x.MemberId, x.StartedAt })
                .IsDescending(false, true)
                .HasDatabaseName("ix_workout_sessions_member_id_started_at");

            entity.HasIndex(x => new { x.MemberId, x.VietnamDate })
                .HasDatabaseName("ix_workout_sessions_member_id_vietnam_date");

            entity.HasOne(x => x.Member)
                .WithMany()
                .HasForeignKey(x => x.MemberId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Plan)
                .WithMany()
                .HasForeignKey(x => x.PlanId)
                .OnDelete(DeleteBehavior.SetNull);

            entity.HasOne(x => x.Booking)
                .WithMany()
                .HasForeignKey(x => x.BookingId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<WorkoutSet>(entity =>
        {
            entity.ToTable("workout_sets", table =>
            {
                table.HasCheckConstraint("ck_workout_sets_set_no_positive", "set_no > 0");
                table.HasCheckConstraint("ck_workout_sets_reps_positive", "reps > 0");
                table.HasCheckConstraint("ck_workout_sets_weight_kg_non_negative", "weight_kg >= 0");
                table.HasCheckConstraint("ck_workout_sets_rpe_range", "rpe IS NULL OR (rpe >= 1 AND rpe <= 10)");
            });

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.SessionId)
                .HasColumnName("session_id")
                .IsRequired();

            entity.Property(x => x.ClientUuid)
                .HasColumnName("client_uuid")
                .IsRequired();

            entity.Property(x => x.ExerciseId)
                .HasColumnName("exercise_id")
                .IsRequired();

            entity.Property(x => x.SubstitutedFromExerciseId)
                .HasColumnName("substituted_from_exercise_id");

            entity.Property(x => x.SetNo)
                .HasColumnName("set_no")
                .IsRequired();

            entity.Property(x => x.Reps)
                .HasColumnName("reps")
                .IsRequired();

            entity.Property(x => x.WeightKg)
                .HasColumnName("weight_kg")
                .HasPrecision(7, 2)
                .IsRequired();

            entity.Property(x => x.Rpe)
                .HasColumnName("rpe")
                .HasPrecision(4, 1);

            entity.Property(x => x.Note)
                .HasColumnName("note")
                .HasMaxLength(500);

            entity.Property(x => x.CompletedAt)
                .HasColumnName("completed_at")
                .IsRequired();

            entity.Property(x => x.SyncedAt)
                .HasColumnName("synced_at")
                .IsRequired();

            entity.HasIndex(x => x.ClientUuid)
                .IsUnique()
                .HasDatabaseName("ix_workout_sets_client_uuid");

            entity.HasIndex(x => new { x.SessionId, x.ExerciseId, x.SetNo })
                .HasDatabaseName("ix_workout_sets_session_exercise_set_no");

            entity.HasOne(x => x.Session)
                .WithMany(s => s.Sets)
                .HasForeignKey(x => x.SessionId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Exercise)
                .WithMany()
                .HasForeignKey(x => x.ExerciseId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.SubstitutedFromExercise)
                .WithMany()
                .HasForeignKey(x => x.SubstitutedFromExerciseId)
                .OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<DailyNutritionTarget>(entity =>
        {
            entity.ToTable("daily_nutrition_targets", table =>
            {
                table.HasCheckConstraint("ck_daily_nutrition_targets_water_positive", "water_ml > 0");
                table.HasCheckConstraint("ck_daily_nutrition_targets_pal_positive", "pal > 0");
            });

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.MemberId)
                .HasColumnName("member_id")
                .IsRequired();

            entity.Property(x => x.TargetDate)
                .HasColumnName("target_date")
                .IsRequired();

            entity.Property(x => x.IsTrainingDay)
                .HasColumnName("is_training_day")
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(x => x.IsUnder18)
                .HasColumnName("is_under_18")
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(x => x.Pal)
                .HasColumnName("pal")
                .HasPrecision(4, 2)
                .IsRequired();

            entity.Property(x => x.GoalSnapshot)
                .HasColumnName("goal_snapshot")
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();

            entity.Property(x => x.TargetKcal)
                .HasColumnName("target_kcal")
                .HasPrecision(8, 2);

            entity.Property(x => x.ProteinG)
                .HasColumnName("protein_g")
                .HasPrecision(7, 2);

            entity.Property(x => x.CarbG)
                .HasColumnName("carb_g")
                .HasPrecision(7, 2);

            entity.Property(x => x.FatG)
                .HasColumnName("fat_g")
                .HasPrecision(7, 2);

            entity.Property(x => x.WaterMl)
                .HasColumnName("water_ml")
                .IsRequired();

            entity.Property(x => x.BmiAdjustedClampApplied)
                .HasColumnName("bmi_adjusted_clamp_applied")
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(x => x.FormulaVersion)
                .HasColumnName("formula_version")
                .HasMaxLength(64)
                .IsRequired();

            entity.Property(x => x.SourcesJson)
                .HasColumnName("sources_json")
                .HasColumnType("jsonb")
                .HasDefaultValue("[]")
                .IsRequired();

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.HasIndex(x => new { x.MemberId, x.TargetDate })
                .IsUnique()
                .HasDatabaseName("ix_daily_nutrition_targets_member_id_target_date");

            entity.HasOne(x => x.Member)
                .WithMany()
                .HasForeignKey(x => x.MemberId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DailyIntakeLog>(entity =>
        {
            entity.ToTable("daily_intake_logs", table =>
            {
                table.HasCheckConstraint(
                    "ck_daily_intake_logs_servings_range",
                    "servings > 0 AND servings <= 20");
                table.HasCheckConstraint(
                    "ck_daily_intake_logs_macros_non_negative",
                    "kcal >= 0 AND protein_g >= 0 AND carb_g >= 0 AND fat_g >= 0");
            });

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.MemberId)
                .HasColumnName("member_id")
                .IsRequired();

            entity.Property(x => x.LogDate)
                .HasColumnName("log_date")
                .IsRequired();

            entity.Property(x => x.MealType)
                .HasColumnName("meal_type")
                .HasConversion<string>()
                .HasMaxLength(24)
                .IsRequired();

            entity.Property(x => x.FoodItemId)
                .HasColumnName("food_item_id")
                .IsRequired();

            entity.Property(x => x.Servings)
                .HasColumnName("servings")
                .HasPrecision(6, 2)
                .IsRequired();

            entity.Property(x => x.Kcal)
                .HasColumnName("kcal")
                .HasPrecision(8, 2)
                .IsRequired();

            entity.Property(x => x.ProteinG)
                .HasColumnName("protein_g")
                .HasPrecision(7, 2)
                .IsRequired();

            entity.Property(x => x.CarbG)
                .HasColumnName("carb_g")
                .HasPrecision(7, 2)
                .IsRequired();

            entity.Property(x => x.FatG)
                .HasColumnName("fat_g")
                .HasPrecision(7, 2)
                .IsRequired();

            entity.Property(x => x.LoggedAt)
                .HasColumnName("logged_at")
                .IsRequired();

            entity.HasIndex(x => new { x.MemberId, x.LogDate })
                .HasDatabaseName("ix_daily_intake_logs_member_id_log_date");

            entity.HasOne(x => x.Member)
                .WithMany()
                .HasForeignKey(x => x.MemberId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.FoodItem)
                .WithMany()
                .HasForeignKey(x => x.FoodItemId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<AiApiKey>(entity =>
        {
            entity.ToTable("ai_api_keys", table =>
            {
                table.HasCheckConstraint("ck_ai_api_keys_failure_count_non_negative", "failure_count >= 0");
            });

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.Provider)
                .HasColumnName("provider")
                .HasMaxLength(32)
                .IsRequired();

            entity.Property(x => x.Label)
                .HasColumnName("label")
                .HasMaxLength(100)
                .IsRequired();

            entity.Property(x => x.KeyCiphertext)
                .HasColumnName("key_ciphertext")
                .IsRequired();

            entity.Property(x => x.KeyIv)
                .HasColumnName("key_iv")
                .HasMaxLength(64)
                .IsRequired();

            entity.Property(x => x.KeyHint)
                .HasColumnName("key_hint")
                .HasMaxLength(16)
                .IsRequired();

            entity.Property(x => x.Status)
                .HasColumnName("status")
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();

            entity.Property(x => x.CooldownUntil)
                .HasColumnName("cooldown_until");

            entity.Property(x => x.LastUsedAt)
                .HasColumnName("last_used_at");

            entity.Property(x => x.FailureCount)
                .HasColumnName("failure_count")
                .HasDefaultValue(0)
                .IsRequired();

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.Property(x => x.UpdatedAt)
                .HasColumnName("updated_at")
                .IsRequired();

            entity.HasIndex(x => new { x.Provider, x.Status, x.LastUsedAt })
                .HasDatabaseName("ix_ai_api_keys_provider_status_last_used_at");
        });

        modelBuilder.Entity<AiRoadmap>(entity =>
        {
            entity.ToTable("ai_roadmaps", table =>
            {
                table.HasCheckConstraint("ck_ai_roadmaps_days_range", "days_per_week >= 3 AND days_per_week <= 5");
                table.HasCheckConstraint("ck_ai_roadmaps_dropped_count_non_negative", "dropped_unsafe_exercise_count >= 0");
            });

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.MemberId)
                .HasColumnName("member_id")
                .IsRequired();

            entity.Property(x => x.GeneratedSource)
                .HasColumnName("generated_source")
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();

            entity.Property(x => x.IsUnder18)
                .HasColumnName("is_under_18")
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(x => x.DaysPerWeek)
                .HasColumnName("days_per_week")
                .HasDefaultValue(3)
                .IsRequired();

            entity.Property(x => x.PayloadJson)
                .HasColumnName("payload_json")
                .HasColumnType("jsonb")
                .HasDefaultValue("{}")
                .IsRequired();

            entity.Property(x => x.DisclaimerVi)
                .HasColumnName("disclaimer_vi")
                .HasMaxLength(500)
                .IsRequired();

            entity.Property(x => x.AiDisclosureVi)
                .HasColumnName("ai_disclosure_vi")
                .HasMaxLength(300)
                .IsRequired();

            entity.Property(x => x.EscalationHintVi)
                .HasColumnName("escalation_hint_vi")
                .HasMaxLength(500)
                .IsRequired();

            entity.Property(x => x.DroppedUnsafeExerciseCount)
                .HasColumnName("dropped_unsafe_exercise_count")
                .HasDefaultValue(0)
                .IsRequired();

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.HasIndex(x => new { x.MemberId, x.CreatedAt })
                .IsDescending(false, true)
                .HasDatabaseName("ix_ai_roadmaps_member_id_created_at");

            entity.HasOne(x => x.Member)
                .WithMany()
                .HasForeignKey(x => x.MemberId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AiRoadmapUsage>(entity =>
        {
            entity.ToTable("ai_roadmap_usage", table =>
            {
                table.HasCheckConstraint("ck_ai_roadmap_usage_count_non_negative", "count >= 0");
            });

            entity.HasKey(x => new { x.MemberId, x.UsageDate });

            entity.Property(x => x.MemberId)
                .HasColumnName("member_id");

            entity.Property(x => x.UsageDate)
                .HasColumnName("usage_date");

            entity.Property(x => x.Count)
                .HasColumnName("count")
                .HasDefaultValue(0)
                .IsRequired();

            entity.HasOne(x => x.Member)
                .WithMany()
                .HasForeignKey(x => x.MemberId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<KnowledgeDoc>(entity =>
        {
            entity.ToTable("knowledge_docs");

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.Code)
                .HasColumnName("code")
                .HasMaxLength(64)
                .IsRequired();

            entity.Property(x => x.Title)
                .HasColumnName("title")
                .HasMaxLength(200)
                .IsRequired();

            entity.Property(x => x.ContentChunk)
                .HasColumnName("content_chunk")
                .HasMaxLength(3000)
                .IsRequired();

            entity.Property(x => x.Visibility)
                .HasColumnName("visibility")
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();

            entity.Property(x => x.TagsJson)
                .HasColumnName("tags_json")
                .HasColumnType("jsonb")
                .HasDefaultValue("[]")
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

            entity.HasIndex(x => x.Code)
                .IsUnique()
                .HasDatabaseName("ix_knowledge_docs_code");

            entity.HasIndex(x => new { x.Visibility, x.IsActive })
                .HasDatabaseName("ix_knowledge_docs_visibility_is_active");
        });

        modelBuilder.Entity<AiChatMessage>(entity =>
        {
            entity.ToTable("ai_chat_messages");

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id")
                .UseIdentityByDefaultColumn();

            entity.Property(x => x.UserId)
                .HasColumnName("user_id")
                .IsRequired();

            entity.Property(x => x.Sender)
                .HasColumnName("sender")
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();

            entity.Property(x => x.Content)
                .HasColumnName("content")
                .HasMaxLength(4000)
                .IsRequired();

            entity.Property(x => x.IsFallback)
                .HasColumnName("is_fallback")
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(x => x.IsMedicalRefusal)
                .HasColumnName("is_medical_refusal")
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(x => x.VisibilityTier)
                .HasColumnName("visibility_tier")
                .HasMaxLength(16)
                .IsRequired();

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.HasIndex(x => new { x.UserId, x.Id })
                .IsDescending(false, true)
                .HasDatabaseName("ix_ai_chat_messages_user_id_id");

            entity.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DirectChatThread>(entity =>
        {
            entity.ToTable("direct_chat_threads");

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.MemberId)
                .HasColumnName("member_id")
                .IsRequired();

            entity.Property(x => x.PtId)
                .HasColumnName("pt_id")
                .IsRequired();

            entity.Property(x => x.SubscriptionId)
                .HasColumnName("subscription_id")
                .IsRequired();

            entity.Property(x => x.IsReadOnly)
                .HasColumnName("is_read_only")
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(x => x.ReadOnlyReason)
                .HasColumnName("read_only_reason")
                .HasMaxLength(256);

            entity.Property(x => x.LastMessageAt)
                .HasColumnName("last_message_at");

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.Property(x => x.UpdatedAt)
                .HasColumnName("updated_at")
                .IsRequired();

            entity.HasIndex(x => new { x.SubscriptionId, x.PtId })
                .IsUnique()
                .HasDatabaseName("ix_direct_chat_threads_subscription_id_pt_id");

            entity.HasIndex(x => new { x.MemberId, x.UpdatedAt })
                .IsDescending(false, true)
                .HasDatabaseName("ix_direct_chat_threads_member_id_updated_at");

            entity.HasIndex(x => new { x.PtId, x.UpdatedAt })
                .IsDescending(false, true)
                .HasDatabaseName("ix_direct_chat_threads_pt_id_updated_at");

            entity.HasOne(x => x.Member)
                .WithMany()
                .HasForeignKey(x => x.MemberId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Pt)
                .WithMany()
                .HasForeignKey(x => x.PtId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.Subscription)
                .WithMany()
                .HasForeignKey(x => x.SubscriptionId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<DirectChatMessage>(entity =>
        {
            entity.ToTable("direct_chat_messages");

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id")
                .UseIdentityByDefaultColumn();

            entity.Property(x => x.ThreadId)
                .HasColumnName("thread_id")
                .IsRequired();

            entity.Property(x => x.SenderId)
                .HasColumnName("sender_id")
                .IsRequired();

            entity.Property(x => x.Text)
                .HasColumnName("text")
                .HasMaxLength(2000);

            entity.Property(x => x.ImageUrl)
                .HasColumnName("image_url")
                .HasMaxLength(500);

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.HasIndex(x => new { x.ThreadId, x.Id })
                .IsDescending(false, true)
                .HasDatabaseName("ix_direct_chat_messages_thread_id_id");

            entity.HasOne(x => x.Thread)
                .WithMany()
                .HasForeignKey(x => x.ThreadId)
                .OnDelete(DeleteBehavior.Cascade);

            entity.HasOne(x => x.Sender)
                .WithMany()
                .HasForeignKey(x => x.SenderId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<Notification>(entity =>
        {
            entity.ToTable("notifications");

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id")
                .UseIdentityByDefaultColumn();

            entity.Property(x => x.UserId)
                .HasColumnName("user_id")
                .IsRequired();

            entity.Property(x => x.Type)
                .HasColumnName("type")
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();

            entity.Property(x => x.Title)
                .HasColumnName("title")
                .HasMaxLength(200)
                .IsRequired();

            entity.Property(x => x.Body)
                .HasColumnName("body")
                .HasMaxLength(1000)
                .IsRequired();

            entity.Property(x => x.DeepLink)
                .HasColumnName("deep_link")
                .HasMaxLength(300);

            entity.Property(x => x.DedupeKey)
                .HasColumnName("dedupe_key")
                .HasMaxLength(128);

            entity.Property(x => x.IsRead)
                .HasColumnName("is_read")
                .HasDefaultValue(false)
                .IsRequired();

            entity.Property(x => x.ReadAt)
                .HasColumnName("read_at");

            entity.Property(x => x.ExpiresAt)
                .HasColumnName("expires_at")
                .IsRequired();

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.HasIndex(x => x.DedupeKey)
                .IsUnique()
                .HasFilter("dedupe_key IS NOT NULL")
                .HasDatabaseName("ix_notifications_dedupe_key");

            entity.HasIndex(x => new { x.UserId, x.IsRead, x.CreatedAt })
                .IsDescending(false, false, true)
                .HasDatabaseName("ix_notifications_user_id_is_read_created_at");

            entity.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PushSubscriptionRecord>(entity =>
        {
            entity.ToTable("push_subscriptions");

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.UserId)
                .HasColumnName("user_id")
                .IsRequired();

            entity.Property(x => x.Endpoint)
                .HasColumnName("endpoint")
                .HasMaxLength(1000)
                .IsRequired();

            entity.Property(x => x.P256dh)
                .HasColumnName("p256dh")
                .HasMaxLength(256)
                .IsRequired();

            entity.Property(x => x.Auth)
                .HasColumnName("auth")
                .HasMaxLength(128)
                .IsRequired();

            entity.Property(x => x.UserAgent)
                .HasColumnName("user_agent")
                .HasMaxLength(300);

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.HasIndex(x => x.Endpoint)
                .IsUnique()
                .HasDatabaseName("ix_push_subscriptions_endpoint");

            entity.HasIndex(x => x.UserId)
                .HasDatabaseName("ix_push_subscriptions_user_id");

            entity.HasOne(x => x.User)
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RetentionDispatchLog>(entity =>
        {
            entity.ToTable("retention_dispatch_logs");

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.MemberId)
                .HasColumnName("member_id")
                .IsRequired();

            entity.Property(x => x.DispatchedAt)
                .HasColumnName("dispatched_at")
                .IsRequired();

            entity.Property(x => x.Channel)
                .HasColumnName("channel")
                .HasMaxLength(32)
                .IsRequired();

            entity.Property(x => x.ApprovedByUserId)
                .HasColumnName("approved_by_user_id");

            entity.Property(x => x.Note)
                .HasColumnName("note")
                .HasMaxLength(500);

            entity.HasIndex(x => new { x.MemberId, x.DispatchedAt })
                .IsDescending(false, true)
                .HasDatabaseName("ix_retention_dispatch_logs_member_id_dispatched_at");

            entity.HasOne(x => x.Member)
                .WithMany()
                .HasForeignKey(x => x.MemberId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ChurnRiskAssessment>(entity =>
        {
            entity.ToTable("churn_risk_assessments", table =>
            {
                table.HasCheckConstraint(
                    "ck_churn_risk_assessments_score_range",
                    "risk_score >= 0 AND risk_score <= 100");
                table.HasCheckConstraint(
                    "ck_churn_risk_assessments_days_non_negative",
                    "days_since_last_activity >= 0");
            });

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id)
                .HasColumnName("id");

            entity.Property(x => x.MemberId)
                .HasColumnName("member_id")
                .IsRequired();

            entity.Property(x => x.AssessmentDate)
                .HasColumnName("assessment_date")
                .IsRequired();

            entity.Property(x => x.Mode)
                .HasColumnName("mode")
                .HasConversion<string>()
                .HasMaxLength(32)
                .IsRequired();

            entity.Property(x => x.RiskScore)
                .HasColumnName("risk_score")
                .HasPrecision(5, 2)
                .IsRequired();

            entity.Property(x => x.RiskLevel)
                .HasColumnName("risk_level")
                .HasConversion<string>()
                .HasMaxLength(16)
                .IsRequired();

            entity.Property(x => x.DaysSinceLastActivity)
                .HasColumnName("days_since_last_activity")
                .IsRequired();

            entity.Property(x => x.TopReasonsJson)
                .HasColumnName("top_reasons_json")
                .HasColumnType("jsonb")
                .IsRequired();

            entity.Property(x => x.AdminApprovedAt)
                .HasColumnName("admin_approved_at");

            entity.Property(x => x.AdminApprovedByUserId)
                .HasColumnName("admin_approved_by_user_id");

            entity.Property(x => x.CreatedAt)
                .HasColumnName("created_at")
                .IsRequired();

            entity.HasIndex(x => new { x.MemberId, x.AssessmentDate })
                .IsUnique()
                .HasDatabaseName("ux_churn_risk_assessments_member_id_assessment_date");

            entity.HasIndex(x => new { x.AssessmentDate, x.RiskLevel })
                .HasDatabaseName("ix_churn_risk_assessments_assessment_date_risk_level");

            entity.HasOne(x => x.Member)
                .WithMany()
                .HasForeignKey(x => x.MemberId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MemberPwaPreference>(entity =>
        {
            entity.ToTable("member_pwa_preferences", table =>
            {
                table.HasCheckConstraint(
                    "ck_member_pwa_preferences_water_interval",
                    "water_reminder_interval_minutes >= 30 AND water_reminder_interval_minutes <= 360");
            });

            entity.HasKey(x => x.MemberId);

            entity.Property(x => x.MemberId).HasColumnName("member_id");
            entity.Property(x => x.WaterReminderEnabled).HasColumnName("water_reminder_enabled").IsRequired();
            entity.Property(x => x.WaterReminderIntervalMinutes).HasColumnName("water_reminder_interval_minutes").IsRequired();
            entity.Property(x => x.WaterReminderStartHour).HasColumnName("water_reminder_start_hour").IsRequired();
            entity.Property(x => x.WaterReminderEndHour).HasColumnName("water_reminder_end_hour").IsRequired();
            entity.Property(x => x.LastWaterReminderSentAt).HasColumnName("last_water_reminder_sent_at");

            entity.Property(x => x.StravaConnected).HasColumnName("strava_connected").IsRequired();
            entity.Property(x => x.StravaAthleteId).HasColumnName("strava_athlete_id").HasMaxLength(64);
            entity.Property(x => x.StravaAthleteName).HasColumnName("strava_athlete_name").HasMaxLength(150);
            entity.Property(x => x.StravaAccessToken).HasColumnName("strava_access_token").HasMaxLength(512);
            entity.Property(x => x.StravaRefreshToken).HasColumnName("strava_refresh_token").HasMaxLength(512);
            entity.Property(x => x.StravaTokenExpiresAt).HasColumnName("strava_token_expires_at");
            entity.Property(x => x.StravaConnectedAt).HasColumnName("strava_connected_at");
            entity.Property(x => x.StravaMode).HasColumnName("strava_mode").HasMaxLength(32);
            entity.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();

            entity.HasOne(x => x.Member)
                .WithMany()
                .HasForeignKey(x => x.MemberId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<DailyWaterLog>(entity =>
        {
            entity.ToTable("daily_water_logs", table =>
            {
                table.HasCheckConstraint(
                    "ck_daily_water_logs_amount_ml",
                    "amount_ml >= 10 AND amount_ml <= 2000");
            });

            entity.HasKey(x => x.Id);

            entity.Property(x => x.Id).HasColumnName("id");
            entity.Property(x => x.MemberId).HasColumnName("member_id").IsRequired();
            entity.Property(x => x.LogDate).HasColumnName("log_date").IsRequired();
            entity.Property(x => x.AmountMl).HasColumnName("amount_ml").IsRequired();
            entity.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();

            entity.HasIndex(x => new { x.MemberId, x.LogDate })
                .HasDatabaseName("ix_daily_water_logs_member_id_log_date");

            entity.HasOne(x => x.Member)
                .WithMany()
                .HasForeignKey(x => x.MemberId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }
}
