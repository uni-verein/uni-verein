using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using UniVerein.DAL.Entities;
using UniVerein.DAL.Entities.Enums;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using UniVerein.DAL.Identity;

namespace UniVerein.DAL.Data;

internal class AppDbContext : DbContext
{
    private readonly TimeProvider _timeProvider;
    private readonly ITenantProvider? _tenantProvider;

    public AppDbContext(DbContextOptions<AppDbContext> o, TimeProvider timeProvider, ITenantProvider? tenantProvider = null) : base(o)
    {
        _timeProvider = timeProvider;
        _tenantProvider = tenantProvider;
    }

    public bool SuppressAutoTimestamps { get; set; }

    public DateTimeOffset UtcNow => _timeProvider.GetUtcNow();

    public Guid CurrentTenantId => _tenantProvider?.TenantId ?? TenantEntity.DefaultId;

    internal DbSet<TenantEntity> Tenants => Set<TenantEntity>();

    internal DbSet<MemberEntity> Members => Set<MemberEntity>();
    internal DbSet<UserEntity> Users => Set<UserEntity>();
    internal DbSet<UserClaimEntity> UserClaims => Set<UserClaimEntity>();
    internal DbSet<ContributionEntity> Contributions => Set<ContributionEntity>();
    internal DbSet<ContributionPlanEntity> ContributionPlans => Set<ContributionPlanEntity>();
    internal DbSet<MailSettingsEntity> MailSettings => Set<MailSettingsEntity>();
    internal DbSet<LinkSettingsEntity> LinkSettings => Set<LinkSettingsEntity>();
    internal DbSet<AuditLogEntity> AuditLogs => Set<AuditLogEntity>();
    internal DbSet<CreditorConfigEntity> CreditorConfigs => Set<CreditorConfigEntity>();
    internal DbSet<WebPageConfigEntity> WebPageConfigs => Set<WebPageConfigEntity>();
    internal DbSet<EnrollFormSettingsEntity> EnrollFormSettings => Set<EnrollFormSettingsEntity>();
    internal DbSet<SepaExportEntity> SepaExports => Set<SepaExportEntity>();
    internal DbSet<MemberCategoryEntity> MemberCategories => Set<MemberCategoryEntity>();
    internal DbSet<FirmwareVersionEntity> FirmwareVersions => Set<FirmwareVersionEntity>();
    internal DbSet<FirmwareVersionNotificationEntity> FirmwareVersionNotifications => Set<FirmwareVersionNotificationEntity>();
    internal DbSet<ReceiptEntity> Receipts => Set<ReceiptEntity>();
    internal DbSet<ReceiptCategoryEntity> ReceiptCategories => Set<ReceiptCategoryEntity>();
    internal DbSet<ReceiptFileEntity> ReceiptFiles => Set<ReceiptFileEntity>();
    internal DbSet<IncomeEntity> Incomes => Set<IncomeEntity>();
    internal DbSet<IncomeCategoryEntity> IncomeCategories => Set<IncomeCategoryEntity>();
    internal DbSet<PaymentAcknowledgementEntity> PaymentAcknowledgements => Set<PaymentAcknowledgementEntity>();
    internal DbSet<BookingNumberEntity> BookingNumbers => Set<BookingNumberEntity>();
    internal DbSet<UserSettingEntity> UserSettings => Set<UserSettingEntity>();
    internal DbSet<PendingSelfEnrollmentEntity> PendingSelfEnrollments => Set<PendingSelfEnrollmentEntity>();
    internal DbSet<CalendarEventEntity> CalendarEvents => Set<CalendarEventEntity>();
    internal DbSet<CalendarCategoryEntity> CalendarCategories => Set<CalendarCategoryEntity>();
    internal DbSet<CalendarEventParticipantEntity> CalendarEventParticipants => Set<CalendarEventParticipantEntity>();
    internal DbSet<CalendarEventSubscriptionEntity> CalendarEventSubscriptions => Set<CalendarEventSubscriptionEntity>();
    internal DbSet<NotificationEntity> Notifications => Set<NotificationEntity>();
    internal DbSet<CalendarReminderLogEntity> CalendarReminderLogs => Set<CalendarReminderLogEntity>();
    internal DbSet<CalendarFeedTokenEntity> CalendarFeedTokens => Set<CalendarFeedTokenEntity>();
    internal DbSet<CalendarSettingsEntity> CalendarSettings => Set<CalendarSettingsEntity>();
    internal DbSet<UserRecoveryCodeEntity> UserRecoveryCodes => Set<UserRecoveryCodeEntity>();
    internal DbSet<UserDeviceEntity> UserDevices => Set<UserDeviceEntity>();
    internal DbSet<UserInvitationEntity> UserInvitations => Set<UserInvitationEntity>();
    internal DbSet<DataProtectionKeyEntity> DataProtectionKeys => Set<DataProtectionKeyEntity>();


    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<UserEntity>()
            .Property(u => u.Role)
            .HasConversion<string>();

        modelBuilder.Entity<UserEntity>()
            .HasQueryFilter(nameof(QueryFilter.SOFT_DELETE), x => x.DeletedAt == null);

        ConfigureIdentity(modelBuilder);


        modelBuilder.Entity<ContributionPlanEntity>()
            .Property(x => x.Interval)
            .HasConversion<string>();

        modelBuilder.Entity<ContributionPlanEntity>()
            .HasQueryFilter(nameof(QueryFilter.SOFT_DELETE), x => x.DeletedAt == null);

        modelBuilder.Entity<ContributionPlanEntity>()
            .HasIndex(x => x.TenantId, "IX_ContributionPlans_tenant_id_default")
            .IsUnique()
            .HasFilter("is_default AND deleted_at IS NULL");


        modelBuilder.Entity<MemberEntity>()
            .Property(x => x.TaskWithinTheClub)
            .HasConversion<string>();

        modelBuilder.Entity<MemberEntity>()
            .Property(x => x.Gender)
            .HasConversion<string>();

        modelBuilder.Entity<MemberEntity>()
            .Property(x => x.MembershipStatus)
            .HasConversion<string>()
            .HasDefaultValue(MembershipStatus.MEMBER);

        modelBuilder.Entity<MemberEntity>()
            .Property(x => x.BulkMail)
            .HasConversion<string>();

        modelBuilder.Entity<MemberEntity>()
            .Property(x => x.AcademicDegree)
            .HasConversion<string>();


        modelBuilder.Entity<MemberCategoryEntity>()
            .HasQueryFilter(nameof(QueryFilter.SOFT_DELETE), x => x.DeletedAt == null);


        modelBuilder.Entity<FirmwareVersionEntity>()
            .HasIndex(f => f.Version)
            .IsUnique();


        modelBuilder.Entity<FirmwareVersionNotificationEntity>()
            .HasIndex(n => new { n.FirmwareVersionId, n.UserId })
            .IsUnique();

        modelBuilder.Entity<FirmwareVersionNotificationEntity>()
            .HasOne(n => n.FirmwareVersion)
            .WithMany(f => f.Notifications)
            .HasForeignKey(n => n.FirmwareVersionId);


        modelBuilder.Entity<ReceiptEntity>()
            .Property(x => x.PaymentMethod)
            .HasConversion<string>();

        modelBuilder.Entity<ReceiptEntity>()
            .HasMany(r => r.Files)
            .WithOne(i => i.Receipt)
            .HasForeignKey(i => i.ReceiptId);

        modelBuilder.Entity<ReceiptEntity>()
            .HasOne(r => r.User)
            .WithMany()
            .HasForeignKey(r => r.UserId)
            .IsRequired(false);

        modelBuilder.Entity<ReceiptCategoryEntity>()
            .Property(x => x.TaxArea)
            .HasConversion<string>()
            .HasDefaultValue(TaxArea.NON_PROFIT);

        modelBuilder.Entity<ReceiptCategoryEntity>()
            .HasQueryFilter(nameof(QueryFilter.SOFT_DELETE), x => x.DeletedAt == null);


        modelBuilder.Entity<IncomeCategoryEntity>()
            .Property(x => x.TaxArea)
            .HasConversion<string>()
            .HasDefaultValue(TaxArea.NON_PROFIT);

        modelBuilder.Entity<IncomeCategoryEntity>()
            .HasQueryFilter(nameof(QueryFilter.SOFT_DELETE), x => x.DeletedAt == null);

        modelBuilder.Entity<PaymentAcknowledgementEntity>()
            .HasIndex(x => new { x.TenantId, x.Year, x.Sequence })
            .IsUnique();

        modelBuilder.Entity<PaymentAcknowledgementEntity>()
            .HasIndex(x => x.ContributionId)
            .IsUnique();

        modelBuilder.Entity<PaymentAcknowledgementEntity>()
            .HasIndex(x => x.IncomeId)
            .IsUnique();

        modelBuilder.Entity<BookingNumberEntity>()
            .Property(x => x.Kind)
            .HasConversion<string>();

        modelBuilder.Entity<BookingNumberEntity>()
            .HasIndex(x => new { x.TenantId, x.Year, x.Kind, x.Sequence })
            .IsUnique();

        modelBuilder.Entity<BookingNumberEntity>()
            .HasIndex(x => x.ContributionId)
            .IsUnique();

        modelBuilder.Entity<BookingNumberEntity>()
            .HasIndex(x => x.IncomeId)
            .IsUnique();

        modelBuilder.Entity<BookingNumberEntity>()
            .HasIndex(x => x.ReceiptId)
            .IsUnique();


        modelBuilder.Entity<UserSettingEntity>()
            .Property(x => x.Type)
            .HasConversion<string>();

        modelBuilder.Entity<UserSettingEntity>()
            .HasIndex(x => new { x.UserId, x.Type })
            .IsUnique();

        modelBuilder.Entity<UserSettingEntity>()
            .HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId);


        modelBuilder.Entity<PendingSelfEnrollmentEntity>()
            .Property(x => x.Status)
            .HasConversion<string>();

        modelBuilder.Entity<PendingSelfEnrollmentEntity>()
            .Property(x => x.Gender)
            .HasConversion<string>();

        modelBuilder.Entity<PendingSelfEnrollmentEntity>()
            .Property(x => x.BulkMail)
            .HasConversion<string>();

        modelBuilder.Entity<PendingSelfEnrollmentEntity>()
            .Property(x => x.AcademicDegree)
            .HasConversion<string>();

        modelBuilder.Entity<PendingSelfEnrollmentEntity>()
            .HasOne(x => x.MemberCategory)
            .WithMany()
            .HasForeignKey(x => x.MemberCategoryId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<PendingSelfEnrollmentEntity>()
            .HasOne(x => x.ContributionPlan)
            .WithMany()
            .HasForeignKey(x => x.ContributionPlanId)
            .OnDelete(DeleteBehavior.SetNull);


        modelBuilder.Entity<CalendarEventEntity>()
            .Property(x => x.Visibility)
            .HasConversion<string>();

        modelBuilder.Entity<CalendarEventEntity>()
            .Property(x => x.Version)
            .IsConcurrencyToken();

        modelBuilder.Entity<CalendarEventEntity>()
            .HasQueryFilter(nameof(QueryFilter.SOFT_DELETE), x => x.DeletedAt == null);

        modelBuilder.Entity<CalendarEventEntity>()
            .HasIndex(x => new { x.TenantId, x.StartAt, x.SeriesEndAt });

        modelBuilder.Entity<CalendarEventEntity>()
            .HasOne(x => x.Owner)
            .WithMany()
            .HasForeignKey(x => x.OwnerUserId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<CalendarEventEntity>()
            .HasOne(x => x.Category)
            .WithMany()
            .HasForeignKey(x => x.CategoryId)
            .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<CalendarEventEntity>()
            .HasMany(x => x.Participants)
            .WithOne(x => x.Event)
            .HasForeignKey(x => x.EventId);

        modelBuilder.Entity<CalendarCategoryEntity>()
            .HasQueryFilter(nameof(QueryFilter.SOFT_DELETE), x => x.DeletedAt == null);

        modelBuilder.Entity<CalendarEventParticipantEntity>()
            .Property(x => x.Role)
            .HasConversion<string>();

        modelBuilder.Entity<CalendarEventParticipantEntity>()
            .HasQueryFilter(nameof(QueryFilter.SOFT_DELETE), x => x.DeletedAt == null);

        modelBuilder.Entity<CalendarEventParticipantEntity>()
            .HasIndex(x => new { x.EventId, x.UserId });

        modelBuilder.Entity<CalendarEventParticipantEntity>()
            .HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);


        modelBuilder.Entity<CalendarEventParticipantEntity>()
            .Property(x => x.RsvpStatus)
            .HasConversion<string>();

        modelBuilder.Entity<CalendarEventSubscriptionEntity>()
            .HasQueryFilter(nameof(QueryFilter.SOFT_DELETE), x => x.DeletedAt == null);

        modelBuilder.Entity<CalendarEventSubscriptionEntity>()
            .HasIndex(x => new { x.EventId, x.UserId });

        modelBuilder.Entity<CalendarEventSubscriptionEntity>()
            .HasOne(x => x.Event)
            .WithMany(x => x.Subscriptions)
            .HasForeignKey(x => x.EventId);

        modelBuilder.Entity<CalendarEventSubscriptionEntity>()
            .HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);


        modelBuilder.Entity<NotificationEntity>()
            .Property(x => x.Type)
            .HasConversion<string>();

        modelBuilder.Entity<NotificationEntity>()
            .HasQueryFilter(nameof(QueryFilter.SOFT_DELETE), x => x.DeletedAt == null);

        modelBuilder.Entity<NotificationEntity>()
            .HasIndex(x => new { x.TenantId, x.UserId, x.CreatedAt })
            .IsDescending(false, false, true);

        modelBuilder.Entity<NotificationEntity>()
            .HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);


        modelBuilder.Entity<CalendarReminderLogEntity>()
            .HasIndex(x => new { x.EventId, x.OccurrenceStart })
            .IsUnique();


        modelBuilder.Entity<UserRecoveryCodeEntity>()
            .HasIndex(x => new { x.UserId, x.CodeHash });

        modelBuilder.Entity<UserRecoveryCodeEntity>()
            .HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<UserDeviceEntity>()
            .HasIndex(x => new { x.TenantId, x.UserId, x.TokenHash })
            .IsUnique();

        modelBuilder.Entity<UserDeviceEntity>()
            .HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<UserInvitationEntity>()
            .HasQueryFilter(nameof(QueryFilter.SOFT_DELETE), x => x.DeletedAt == null);

        modelBuilder.Entity<UserInvitationEntity>()
            .HasIndex(x => x.UserId, "IX_UserInvitations_user_id_active")
            .IsUnique()
            .HasFilter("deleted_at IS NULL");

        modelBuilder.Entity<UserInvitationEntity>()
            .HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<DataProtectionKeyEntity>()
            .HasIndex(x => x.FriendlyName)
            .IsUnique();

        modelBuilder.Entity<CalendarFeedTokenEntity>()
            .HasIndex(x => x.TokenHash)
            .IsUnique();

        modelBuilder.Entity<CalendarFeedTokenEntity>()
            .HasOne(x => x.User)
            .WithMany()
            .HasForeignKey(x => x.UserId)
            .OnDelete(DeleteBehavior.Cascade);


        ConfigureTenant<AuditLogEntity>(modelBuilder, tenantIndex: false);
        ConfigureTenant<BookingNumberEntity>(modelBuilder);
        ConfigureTenant<CalendarCategoryEntity>(modelBuilder);
        ConfigureTenant<CalendarEventEntity>(modelBuilder, tenantIndex: false);
        ConfigureTenant<CalendarEventParticipantEntity>(modelBuilder);
        ConfigureTenant<CalendarEventSubscriptionEntity>(modelBuilder);
        ConfigureTenant<CalendarFeedTokenEntity>(modelBuilder);
        ConfigureTenant<CalendarReminderLogEntity>(modelBuilder);
        ConfigureTenant<CalendarSettingsEntity>(modelBuilder);
        ConfigureTenant<ContributionEntity>(modelBuilder, tenantIndex: false);
        ConfigureTenant<ContributionPlanEntity>(modelBuilder);
        ConfigureTenant<CreditorConfigEntity>(modelBuilder);
        ConfigureTenant<FirmwareVersionNotificationEntity>(modelBuilder);
        ConfigureTenant<IncomeCategoryEntity>(modelBuilder);
        ConfigureTenant<IncomeEntity>(modelBuilder, tenantIndex: false);
        ConfigureTenant<LinkSettingsEntity>(modelBuilder);
        ConfigureTenant<MailSettingsEntity>(modelBuilder);
        ConfigureTenant<MemberCategoryEntity>(modelBuilder);
        ConfigureTenant<MemberEntity>(modelBuilder, tenantIndex: false);
        ConfigureTenant<NotificationEntity>(modelBuilder, tenantIndex: false);
        ConfigureTenant<PaymentAcknowledgementEntity>(modelBuilder);
        ConfigureTenant<PendingSelfEnrollmentEntity>(modelBuilder);
        ConfigureTenant<ReceiptCategoryEntity>(modelBuilder);
        ConfigureTenant<ReceiptEntity>(modelBuilder, tenantIndex: false);
        ConfigureTenant<ReceiptFileEntity>(modelBuilder);
        ConfigureTenant<SepaExportEntity>(modelBuilder);
        ConfigureTenant<UserDeviceEntity>(modelBuilder);
        ConfigureTenant<UserEntity>(modelBuilder);
        ConfigureTenant<UserInvitationEntity>(modelBuilder);
        ConfigureTenant<UserClaimEntity>(modelBuilder);
        ConfigureTenant<UserRecoveryCodeEntity>(modelBuilder);
        ConfigureTenant<UserSettingEntity>(modelBuilder);
        ConfigureTenant<WebPageConfigEntity>(modelBuilder);
        ConfigureTenant<EnrollFormSettingsEntity>(modelBuilder);
        modelBuilder.Entity<EnrollFormSettingsEntity>().HasIndex(x => x.TenantId).IsUnique();

        ConfigureSingleton<CreditorConfigEntity>(modelBuilder, "IX_CreditorConfigs_tenant_id_active");
        ConfigureSingleton<WebPageConfigEntity>(modelBuilder, "IX_WebPageConfigs_tenant_id_active");
        ConfigureSingleton<MailSettingsEntity>(modelBuilder, "IX_MailSettings_tenant_id_active");
        ConfigureSingleton<CalendarSettingsEntity>(modelBuilder, "IX_CalendarSettings_tenant_id_active");

        ConfigureTenantRelationships(modelBuilder);

        modelBuilder.Entity<MemberEntity>().HasIndex(x => new { x.TenantId, x.MemberNumber });
        modelBuilder.Entity<ContributionEntity>().HasIndex(x => new { x.TenantId, x.MemberId });
        modelBuilder.Entity<ContributionEntity>().HasIndex(x => new { x.TenantId, x.DueDate });
        modelBuilder.Entity<ReceiptEntity>().HasIndex(x => new { x.TenantId, x.ReceiptDate });
        modelBuilder.Entity<IncomeEntity>().HasIndex(x => new { x.TenantId, x.IncomeDate });
        modelBuilder.Entity<AuditLogEntity>().HasIndex(x => new { x.TenantId, x.CreatedAt }).IsDescending(false, true);

        if (Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
        {
            ValueConverter<DateTimeOffset?, long?> converter = new ValueConverter<DateTimeOffset?, long?>(
                v => v.HasValue ? v.Value.ToUnixTimeMilliseconds() : null,
                v => v.HasValue ? DateTimeOffset.FromUnixTimeMilliseconds(v.Value) : null
            );

            modelBuilder.Entity<ContributionEntity>()
                .Property(x => x.Paid)
                .HasConversion(converter);

            modelBuilder.Entity<ContributionEntity>()
                .Property(x => x.DeletedAt)
                .HasConversion(converter);

            modelBuilder.Entity<ReceiptEntity>()
                .Property(x => x.Paid)
                .HasConversion(converter);

            modelBuilder.Entity<IncomeEntity>()
                .Property(x => x.Paid)
                .HasConversion(converter);

            modelBuilder.Entity<IncomeEntity>()
                .Property(x => x.DeletedAt)
                .HasConversion(converter);
        }
    }

    private static void ConfigureIdentity(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<UserEntity>(user =>
        {
            user.Property(x => x.ConcurrencyStamp).IsConcurrencyToken();
            user.Ignore(x => x.EmailConfirmed);
            user.Ignore(x => x.PhoneNumber);
            user.Ignore(x => x.PhoneNumberConfirmed);
            user.Ignore(x => x.TwoFactorEnabled);
            user.Ignore(x => x.LockoutEnd);
            user.Ignore(x => x.LockoutEnabled);
            user.Ignore(x => x.AccessFailedCount);

            user.HasIndex(x => new { x.TenantId, x.NormalizedUserName }, "IX_Users_tenant_id_normalized_user_name")
                .IsUnique()
                .HasFilter("deleted_at IS NULL");
            user.HasIndex(x => new { x.TenantId, x.NormalizedEmail }, "IX_Users_tenant_id_normalized_email")
                .IsUnique()
                .HasFilter("deleted_at IS NULL");
        });

        modelBuilder.Entity<UserClaimEntity>(claim =>
        {
            claim.HasOne<UserEntity>()
                .WithMany()
                .HasForeignKey(x => x.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });
    }

    private static void ConfigureSingleton<T>(ModelBuilder modelBuilder, string indexName) where T : class, ITenantEntity
    {
        modelBuilder.Entity<T>()
            .HasIndex(x => x.TenantId, indexName)
            .IsUnique()
            .HasFilter("deleted_at IS NULL");
    }

    private void ConfigureTenant<T>(ModelBuilder modelBuilder, bool tenantIndex = true) where T : class, ITenantEntity
    {
        modelBuilder.Entity<T>().HasQueryFilter(nameof(QueryFilter.TENANT), x => x.TenantId == CurrentTenantId);
        if (tenantIndex)
            modelBuilder.Entity<T>().HasIndex(x => x.TenantId);
        modelBuilder.Entity<T>()
            .HasOne<TenantEntity>()
            .WithMany()
            .HasForeignKey(x => x.TenantId)
            .OnDelete(DeleteBehavior.Restrict);
    }

    // Stamps the tenant on new rows and guards every write against crossing the tenant boundary
    private void StampTenant()
    {
        Guid tenantId = CurrentTenantId;

        foreach (EntityEntry<ITenantEntity> entry in ChangeTracker.Entries<ITenantEntity>())
        {
            if (entry.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted))
                continue;

            if (tenantId == Guid.Empty)
                throw new InvalidOperationException("No tenant is resolved for this operation.");

            if (entry.State == EntityState.Added && entry.Entity.TenantId == Guid.Empty)
            {
                entry.Entity.TenantId = tenantId;
                continue;
            }

            PropertyEntry<ITenantEntity, Guid> tenantProperty = entry.Property(x => x.TenantId);
            if (entry.State != EntityState.Added && tenantProperty.OriginalValue != tenantProperty.CurrentValue)
                throw new TenantViolationException(
                    $"The tenant of an existing {entry.Metadata.ClrType.Name} must not be changed.");

            if (entry.Entity.TenantId != tenantId)
                throw new TenantViolationException(
                    $"A {entry.Metadata.ClrType.Name} of another tenant must not be {entry.State.ToString().ToLowerInvariant()} in this context.");
        }
    }

    private void StampTimestamps()
    {
        IEnumerable<EntityEntry> entries = ChangeTracker
            .Entries()
            .Where(e => e.Entity is ITrackedEntity && (e.State == EntityState.Added || e.State == EntityState.Deleted));

        foreach (EntityEntry? entityEntry in entries)
        {
            ITrackedEntity entity = (ITrackedEntity)entityEntry.Entity;

            if (entityEntry.State == EntityState.Added)
            {
                entity.CreatedAt = _timeProvider.GetUtcNow();
            }
            else if (entityEntry.State == EntityState.Deleted)
            {
                entityEntry.State = EntityState.Modified;
                entity.DeletedAt = _timeProvider.GetUtcNow();
            }
        }
    }

    private void StampIdentityDefaults()
    {
        foreach (EntityEntry<UserEntity> entry in ChangeTracker.Entries<UserEntity>()
                     .Where(e => e.State is EntityState.Added or EntityState.Modified))
        {
            UserEntity user = entry.Entity;
            if (string.IsNullOrEmpty(user.NormalizedUserName))
                user.NormalizedUserName = UserNameNormalizer.Normalize(user.UserName);

            if (string.IsNullOrEmpty(user.SecurityStamp))
                user.SecurityStamp = Guid.NewGuid().ToString("N");

            if (string.IsNullOrEmpty(user.ConcurrencyStamp) && entry.State == EntityState.Added)
                user.ConcurrencyStamp = Guid.NewGuid().ToString("N");
        }
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampTenant();
        StampIdentityDefaults();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        StampTenant();
        StampIdentityDefaults();

        if (!SuppressAutoTimestamps)
            StampTimestamps();

        return await base.SaveChangesAsync(cancellationToken);
    }

    private static void ConfigureTenantRelationships(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<MemberEntity>().HasAlternateKey(x => new { x.TenantId, x.Id });
        modelBuilder.Entity<MemberCategoryEntity>().HasAlternateKey(x => new { x.TenantId, x.Id });
        modelBuilder.Entity<ReceiptCategoryEntity>().HasAlternateKey(x => new { x.TenantId, x.Id });
        modelBuilder.Entity<IncomeCategoryEntity>().HasAlternateKey(x => new { x.TenantId, x.Id });

        modelBuilder.Entity<ContributionEntity>()
            .HasOne(x => x.MemberEntity)
            .WithMany()
            .HasForeignKey(x => new { x.TenantId, x.MemberId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id })
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<MemberEntity>()
            .HasOne(x => x.MemberCategory)
            .WithMany()
            .HasForeignKey(x => new { x.TenantId, x.MemberCategoryId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id });

        modelBuilder.Entity<ReceiptEntity>()
            .HasOne(x => x.Category)
            .WithMany()
            .HasForeignKey(x => new { x.TenantId, x.CategoryId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id });

        modelBuilder.Entity<IncomeEntity>()
            .HasOne(x => x.Category)
            .WithMany()
            .HasForeignKey(x => new { x.TenantId, x.CategoryId })
            .HasPrincipalKey(x => new { x.TenantId, x.Id });
    }

    public Task AcquireMemberRegistryLockAsync()
    {
        return AcquireTenantLockAsync("member-registry");
    }

    public async Task AcquireTenantLockAsync(string name)
    {
        if (!Database.IsNpgsql())
            return;

        string key = $"{name}:{CurrentTenantId}";
        await Database.ExecuteSqlAsync($"SELECT pg_advisory_xact_lock(hashtext({key}))");
    }

    public async Task<int> ForceSaveChangesAsync()
    {
        StampTenant();
        StampIdentityDefaults();
        int result = await base.SaveChangesAsync();
        ChangeTracker.Clear();
        return result;
    }
}
