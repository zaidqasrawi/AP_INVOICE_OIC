
using Microsoft.EntityFrameworkCore;
using APInvoice.Dashboard.Models;

namespace APInvoice.Dashboard.Data
{
    public class ApplicationDbContext : DbContext
    {
        public ApplicationDbContext(
            DbContextOptions<ApplicationDbContext> options)
            : base(options)
        {
        }

        public DbSet<ReportInvoice> ReportInvoices { get; set; }

        public DbSet<ReportInvoiceAttachment>
            ReportInvoiceAttachments { get; set; }

        public DbSet<InvoicePostLog> InvoicePostLogs { get; set; }
        protected override void OnModelCreating(
            ModelBuilder modelBuilder)
        {
            base.OnModelCreating(modelBuilder);

            // ReportInvoices Table

            modelBuilder.Entity<ReportInvoice>(entity =>
            {
                entity.ToTable("ReportInvoices", "dbo");

                entity.HasKey(e => e.InvoiceId);

                entity.Property(e => e.InvoiceId)
                    .HasColumnName("InvoiceId")
                    .ValueGeneratedNever();

                entity.Property(e => e.InvoiceNum)
                    .HasColumnName("InvoiceNum")
                    .HasMaxLength(100)
                    .IsRequired();

                entity.Property(e => e.InvoiceDate)
                    .HasColumnName("InvoiceDate")
                    .HasColumnType("datetimeoffset(3)");

                entity.Property(e => e.InvoiceAmount)
                    .HasColumnName("InvoiceAmount")
                    .HasPrecision(19, 4);

                entity.Property(e => e.InvoiceCurrencyCode)
                    .HasColumnName("InvoiceCurrencyCode")
                    .HasMaxLength(3)
                    .IsRequired();
            });

            // ReportInvoiceAttachments Table

            modelBuilder.Entity<ReportInvoiceAttachment>(entity =>
            {
                entity.ToTable(
                    "ReportInvoiceAttachments", "dbo");

                entity.HasKey(e => new
                {
                    e.InvoiceId,
                    e.AttachedDocumentId
                });

                entity.Property(e => e.InvoiceId)
                    .HasColumnName("InvoiceId")
                    .ValueGeneratedNever();

                entity.Property(e => e.AttachedDocumentId)
                    .HasColumnName("AttachedDocumentId")
                    .ValueGeneratedNever();

                entity.Property(e => e.DocumentId)
                    .HasColumnName("DocumentId");

                entity.Property(e => e.EntityName)
                    .HasColumnName("EntityName")
                    .HasMaxLength(100);

                entity.Property(e => e.AttachmentDate)
                    .HasColumnName("AttachmentDate")
                    .HasColumnType("datetimeoffset(3)");

                entity.Property(e => e.AttachmentCreatedBy)
                    .HasColumnName("AttachmentCreatedBy")
                    .HasMaxLength(255);

                entity.HasOne(e => e.Invoice)
                    .WithMany(e => e.Attachments)
                    .HasForeignKey(e => e.InvoiceId)
                    .OnDelete(DeleteBehavior.NoAction);
            });

            modelBuilder.Entity<InvoicePostLog>(entity =>
            {
                entity.ToTable("InvoicePostLogs", "dbo");

                entity.HasKey(e => e.LogId);

                entity.Property(e => e.LogId)
                    .ValueGeneratedOnAdd();

                entity.Property(e => e.Status)
                    .HasMaxLength(30);

                entity.Property(e => e.CreatedAt)
                    .HasColumnType("datetimeoffset(3)");

                entity.Property(e => e.CompletedAt)
                    .HasColumnType("datetimeoffset(3)");

                entity.HasOne(e => e.Invoice)
                    .WithMany(i => i.PostLogs)
                    .HasForeignKey(e => e.InvoiceId)
                    .OnDelete(DeleteBehavior.NoAction);

                entity.HasIndex(e => new
                    {
                        e.InvoiceId,
                        e.IsMock
                    })
                    .IsUnique()
                    .HasFilter("[BlocksRetry] = 1")
                    .HasDatabaseName("UX_InvoicePostLogs_Active");
            });
        }
    }
}
