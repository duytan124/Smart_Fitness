using SmartFitness.Core.Entities;
using Microsoft.EntityFrameworkCore;

namespace SmartFitness.Infra.Persistence;

public class SmartFitnessDbContext(DbContextOptions<SmartFitnessDbContext> options) : DbContext(options)
{
    public DbSet<EventLog> EventLogs => Set<EventLog>();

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
    }
}
