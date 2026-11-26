using LicenseManager.Api.Models;
using Microsoft.EntityFrameworkCore;

namespace LicenseManager.Api.Data;

// Mapuje schemat systemowy. Operacje na danych tabel użytkowników wykonuje DynamicTableService.
public sealed class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<ManagedTable> ManagedTables => Set<ManagedTable>();
    public DbSet<ManagedColumn> ManagedColumns => Set<ManagedColumn>();
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<AccountSession> AccountSessions => Set<AccountSession>();
    public DbSet<TableBackupSetting> TableBackupSettings => Set<TableBackupSetting>();
    public DbSet<Employee> Employees => Set<Employee>();
    public DbSet<Workgroup> Workgroups => Set<Workgroup>();
    public DbSet<WorkgroupTable> WorkgroupTables => Set<WorkgroupTable>();
    public DbSet<TableGrant> TableGrants => Set<TableGrant>();
    public DbSet<ArchiveFieldRule> ArchiveFieldRules => Set<ArchiveFieldRule>();
    public DbSet<TableViewSetting> TableViewSettings => Set<TableViewSetting>();
    public DbSet<EmployeeTableViewSetting> EmployeeTableViewSettings => Set<EmployeeTableViewSetting>();
    public DbSet<ApplicationSetting> ApplicationSettings => Set<ApplicationSetting>();
    public DbSet<DocumentRetentionSetting> DocumentRetentionSettings => Set<DocumentRetentionSetting>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<NotificationRule> NotificationRules => Set<NotificationRule>();
    public DbSet<RecordAttachment> RecordAttachments => Set<RecordAttachment>();
    public DbSet<InteractionNotificationRule> InteractionNotificationRules => Set<InteractionNotificationRule>();
    public DbSet<PasswordResetRequest> PasswordResetRequests => Set<PasswordResetRequest>();
    public DbSet<SupportTicket> SupportTickets => Set<SupportTicket>();
    public DbSet<SupportMessage> SupportMessages => Set<SupportMessage>();
    public DbSet<RecordChangeSnapshot> RecordChangeSnapshots => Set<RecordChangeSnapshot>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Workgroup>().ToTable("_zl_workgroups").HasIndex(group => group.Name).IsUnique();
        model.Entity<WorkgroupTable>().ToTable("_zl_workgroup_tables").HasKey(link => new { link.WorkgroupId, link.ManagedTableId });
        model.Entity<Workgroup>().HasMany(group => group.Tables).WithOne().HasForeignKey(link => link.WorkgroupId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<WorkgroupTable>().HasOne<ManagedTable>().WithMany().HasForeignKey(link => link.ManagedTableId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<ManagedTable>().ToTable("_lm_tables").HasIndex(x => x.Name).IsUnique();
        model.Entity<ManagedColumn>().ToTable("_lm_columns").HasIndex(x => new { x.ManagedTableId, x.Name }).IsUnique();
        model.Entity<ManagedTable>().HasMany(x => x.Columns).WithOne().HasForeignKey(x => x.ManagedTableId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<Account>().ToTable("_zl_accounts").HasIndex(x => x.Login).IsUnique();
        model.Entity<Account>().HasIndex(x => x.EmployeeId).IsUnique();
        model.Entity<Account>().Property(x => x.Alias).HasMaxLength(60);
        model.Entity<AccountSession>().ToTable("_zl_account_sessions");
        model.Entity<AccountSession>().HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<TableBackupSetting>().ToTable("_lm_table_backup_settings").HasKey(x => x.ManagedTableId);
        model.Entity<TableBackupSetting>().HasOne<ManagedTable>().WithMany().HasForeignKey(x => x.ManagedTableId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<Employee>().HasOne<Workgroup>().WithMany().HasForeignKey(employee => employee.WorkgroupId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<SupportTicket>().HasOne<Workgroup>().WithMany().HasForeignKey(ticket => ticket.WorkgroupId).OnDelete(DeleteBehavior.Restrict);
        model.Entity<Employee>().ToTable("_lm_employees");
        model.Entity<Employee>().HasMany(x => x.Grants).WithOne().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<ManagedTable>().HasMany(x => x.Grants).WithOne().HasForeignKey(x => x.ManagedTableId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<TableGrant>().ToTable("_lm_table_grants").HasKey(x => new { x.EmployeeId, x.ManagedTableId });
        model.Entity<ArchiveFieldRule>().ToTable("_lm_archive_field_rules").HasKey(x => new { x.ManagedTableId, x.ColumnName });
        model.Entity<ArchiveFieldRule>().HasOne<ManagedTable>().WithMany().HasForeignKey(x => x.ManagedTableId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<TableViewSetting>().ToTable("_lm_table_view_settings").HasKey(x => x.ManagedTableId);
        model.Entity<TableViewSetting>().HasOne<ManagedTable>().WithMany().HasForeignKey(x => x.ManagedTableId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<EmployeeTableViewSetting>().ToTable("_lm_employee_table_view_settings").HasKey(x => new { x.EmployeeId, x.ManagedTableId });
        model.Entity<EmployeeTableViewSetting>().HasOne<Employee>().WithMany().HasForeignKey(x => x.EmployeeId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<EmployeeTableViewSetting>().HasOne<ManagedTable>().WithMany().HasForeignKey(x => x.ManagedTableId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<ApplicationSetting>().ToTable("_lm_application_settings").HasKey(x => x.Id);
        // This is a singleton settings row seeded with Id=1, not a database identity column.
        model.Entity<ApplicationSetting>().Property(x => x.Id).ValueGeneratedNever();
        model.Entity<DocumentRetentionSetting>().ToTable("_lm_document_retention").HasKey(x => x.ManagedTableId);
        model.Entity<DocumentRetentionSetting>().HasOne<ManagedTable>().WithMany().HasForeignKey(x => x.ManagedTableId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<AuditEvent>().ToTable("_lm_audit_events").HasIndex(x => x.CreatedAt);
        model.Entity<NotificationRule>().ToTable("_lm_notification_rules");
        model.Entity<NotificationRule>().HasOne<ManagedTable>().WithMany().HasForeignKey(x => x.ManagedTableId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<RecordAttachment>().ToTable("_lm_record_attachments").HasIndex(x => new { x.ManagedTableId, x.RecordKey });
        model.Entity<RecordAttachment>().HasOne<ManagedTable>().WithMany().HasForeignKey(x => x.ManagedTableId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<InteractionNotificationRule>().ToTable("_lm_interaction_notification_rules");
        model.Entity<PasswordResetRequest>().ToTable("_zl_password_reset_requests");
        model.Entity<PasswordResetRequest>().HasOne<Account>().WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<PasswordResetRequest>().HasIndex(x => new { x.AccountId, x.CreatedAt });
        model.Entity<SupportTicket>().ToTable("_zl_support_tickets");
        model.Entity<SupportTicket>().HasOne<Account>().WithMany().HasForeignKey(x => x.CreatedByAccountId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<SupportTicket>().HasIndex(x => new { x.CreatedByAccountId, x.UpdatedAt });
        model.Entity<SupportMessage>().ToTable("_zl_support_messages");
        model.Entity<SupportMessage>().HasOne<SupportTicket>().WithMany().HasForeignKey(x => x.TicketId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<SupportMessage>().HasOne<Account>().WithMany().HasForeignKey(x => x.AuthorAccountId).OnDelete(DeleteBehavior.Cascade);
        model.Entity<SupportMessage>().HasIndex(x => new { x.TicketId, x.CreatedAt });
        model.Entity<RecordChangeSnapshot>().ToTable("_lm_record_change_snapshots").HasIndex(x => new { x.ManagedTableId, x.RecordKey, x.CreatedAt });
        model.Entity<RecordChangeSnapshot>().HasOne<ManagedTable>().WithMany().HasForeignKey(x => x.ManagedTableId).OnDelete(DeleteBehavior.Cascade);
    }
}
