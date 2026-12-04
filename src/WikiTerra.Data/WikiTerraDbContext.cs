using Microsoft.EntityFrameworkCore;
using WikiTerra.Core.Entities;

namespace WikiTerra.Data;

public sealed class WikiTerraDbContext(DbContextOptions<WikiTerraDbContext> options) : DbContext(options)
{
    public DbSet<Boss> Bosses => Set<Boss>();
    public DbSet<BossSection> BossSections => Set<BossSection>();
    public DbSet<BossTip> BossTips => Set<BossTip>();
    public DbSet<BossTrivia> BossTrivia => Set<BossTrivia>();
    public DbSet<BossDrop> BossDrops => Set<BossDrop>();
    public DbSet<Item> Items => Set<Item>();
    public DbSet<Enemy> Enemies => Set<Enemy>();
    public DbSet<SearchEntry> SearchEntries => Set<SearchEntry>();
    public DbSet<AppUser> AppUsers => Set<AppUser>();
    public DbSet<ProgressBoard> ProgressBoards => Set<ProgressBoard>();
    public DbSet<ProgressEntry> ProgressEntries => Set<ProgressEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Boss>(e =>
        {
            e.ToTable("bosses");
            e.HasIndex(b => b.Slug).IsUnique();
            e.Property(b => b.Slug).HasMaxLength(160).IsRequired();
            e.Property(b => b.Name).HasMaxLength(200).IsRequired();
            e.Property(b => b.Tier).HasMaxLength(40);
            e.Property(b => b.Environment).HasMaxLength(240);
            e.Property(b => b.Ai).HasMaxLength(160);
            e.Property(b => b.Knockback).HasMaxLength(160);
            e.Property(b => b.Money).HasMaxLength(160);
            e.Property(b => b.Immunities).HasColumnType("text");
            e.Property(b => b.ImageFile).HasMaxLength(300);
            e.Property(b => b.AnimatedImageFile).HasMaxLength(300);
            e.Property(b => b.Summary).HasColumnType("text");
            e.Property(b => b.Summoning).HasColumnType("text");
            e.HasIndex(b => b.SortOrder);
        });

        modelBuilder.Entity<BossSection>(e =>
        {
            e.ToTable("boss_sections");
            e.Property(s => s.Heading).HasMaxLength(200).IsRequired();
            e.Property(s => s.Body).HasColumnType("mediumtext");
            e.HasOne(s => s.Boss)
                .WithMany(b => b.Sections)
                .HasForeignKey(s => s.BossId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(s => new { s.BossId, s.SortOrder });
        });

        modelBuilder.Entity<BossTip>(e =>
        {
            e.ToTable("boss_tips");
            e.Property(t => t.Text).HasColumnType("mediumtext");
            e.HasOne(t => t.Boss)
                .WithMany(b => b.Tips)
                .HasForeignKey(t => t.BossId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(t => new { t.BossId, t.SortOrder });
        });

        modelBuilder.Entity<BossTrivia>(e =>
        {
            e.ToTable("boss_trivia");
            e.Property(t => t.Text).HasColumnType("mediumtext");
            e.HasOne(t => t.Boss)
                .WithMany(b => b.Trivia)
                .HasForeignKey(t => t.BossId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(t => new { t.BossId, t.SortOrder });
        });

        modelBuilder.Entity<BossDrop>(e =>
        {
            e.ToTable("boss_drops");
            e.Property(d => d.Name).HasMaxLength(240).IsRequired();
            e.Property(d => d.ImageFile).HasMaxLength(300);
            e.Property(d => d.Quantity).HasMaxLength(80);
            e.Property(d => d.Rate).HasMaxLength(80);
            e.HasOne(d => d.Boss)
                .WithMany(b => b.Drops)
                .HasForeignKey(d => d.BossId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(d => new { d.BossId, d.SortOrder });
        });

        modelBuilder.Entity<Item>(e =>
        {
            e.ToTable("items");
            e.Property(i => i.Name).HasMaxLength(240).IsRequired();
            e.Property(i => i.InternalName).HasMaxLength(160);
            e.Property(i => i.ImageFile).HasMaxLength(300);
            e.Property(i => i.Type).HasMaxLength(200);
            e.Property(i => i.DamageType).HasMaxLength(80);
            e.Property(i => i.Tooltip).HasColumnType("text");
            e.Property(i => i.BuyPrice).HasMaxLength(120);
            e.Property(i => i.SellPrice).HasMaxLength(120);
            e.HasIndex(i => i.Name);
            e.HasIndex(i => i.ItemId);
            e.HasIndex(i => i.Type);
        });

        modelBuilder.Entity<Enemy>(e =>
        {
            e.ToTable("enemies");
            e.Property(n => n.Name).HasMaxLength(240).IsRequired();
            e.Property(n => n.ImageFile).HasMaxLength(300);
            e.Property(n => n.Types).HasMaxLength(240);
            e.Property(n => n.Environment).HasMaxLength(240);
            e.Property(n => n.Ai).HasMaxLength(160);
            e.Property(n => n.Knockback).HasMaxLength(160);
            e.Property(n => n.Money).HasMaxLength(160);
            e.Property(n => n.Immunities).HasColumnType("text");
            e.HasIndex(n => n.Name);
            e.HasIndex(n => n.Environment);
            e.HasIndex(n => n.NpcId);
        });

        modelBuilder.Entity<SearchEntry>(e =>
        {
            e.ToTable("search_entries");
            e.Property(s => s.Slug).HasMaxLength(200).IsRequired();
            e.Property(s => s.Title).HasMaxLength(240).IsRequired();
            e.Property(s => s.Subtitle).HasMaxLength(400);
            e.Property(s => s.ImageFile).HasMaxLength(300);
            e.Property(s => s.Keywords).HasColumnType("text");
            e.Property(s => s.Body).HasColumnType("mediumtext");
            e.HasIndex(s => s.Kind);
            e.HasIndex(s => s.Title);
            e.HasIndex(s => new { s.Kind, s.Slug }).IsUnique();
        });

        modelBuilder.Entity<AppUser>(e =>
        {
            e.ToTable("app_users");
            e.Property(u => u.Email).HasMaxLength(256).IsRequired();
            e.Property(u => u.DisplayName).HasMaxLength(120).IsRequired();
            e.Property(u => u.PasswordHash).HasMaxLength(512).IsRequired();
            e.HasIndex(u => u.Email).IsUnique();
        });

        modelBuilder.Entity<ProgressBoard>(e =>
        {
            e.ToTable("progress_boards");
            e.Property(b => b.Token).HasMaxLength(80).IsRequired();
            e.Property(b => b.DisplayName).HasMaxLength(120);
            e.HasIndex(b => b.Token).IsUnique();
            e.HasIndex(b => b.UserId).IsUnique();
            e.HasOne(b => b.User)
                .WithMany(u => u.Boards)
                .HasForeignKey(b => b.UserId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<ProgressEntry>(e =>
        {
            e.ToTable("progress_entries");
            e.Property(p => p.BossSlug).HasMaxLength(160).IsRequired();
            e.Property(p => p.Notes).HasColumnType("text");
            e.HasOne(p => p.Board)
                .WithMany(b => b.Entries)
                .HasForeignKey(p => p.ProgressBoardId)
                .OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(p => new { p.ProgressBoardId, p.BossSlug }).IsUnique();
        });
    }
}
