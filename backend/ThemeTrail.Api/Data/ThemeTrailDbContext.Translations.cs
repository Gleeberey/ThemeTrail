using Microsoft.EntityFrameworkCore;
using ThemeTrail.Api.Models;

namespace ThemeTrail.Api.Data;

public partial class ThemeTrailDbContext
{
    public virtual DbSet<CityTranslation> CityTranslations { get; set; }

    public virtual DbSet<ThemeTranslation> ThemeTranslations { get; set; }

    public virtual DbSet<RouteTranslation> RouteTranslations { get; set; }

    public virtual DbSet<PlaceTranslation> PlaceTranslations { get; set; }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<CityTranslation>(entity =>
        {
            entity.ToTable("city_translations");
            entity.HasKey(e => new { e.CityId, e.Locale }).HasName("pk_city_translations");
            entity.Property(e => e.CityId).HasColumnName("city_id");
            entity.Property(e => e.Locale).HasMaxLength(5).HasColumnName("locale");
            entity.Property(e => e.Name).HasMaxLength(150).HasColumnName("name");
            entity.Property(e => e.NameSource).HasMaxLength(20).HasColumnName("name_source");
            entity.Property(e => e.Description).HasColumnName("description");
            entity.Property(e => e.DescriptionSource).HasMaxLength(20).HasColumnName("description_source");
            entity.HasOne<City>().WithMany(c => c.Translations).HasForeignKey(e => e.CityId);
        });

        modelBuilder.Entity<ThemeTranslation>(entity =>
        {
            entity.ToTable("theme_translations");
            entity.HasKey(e => new { e.ThemeId, e.Locale }).HasName("pk_theme_translations");
            entity.Property(e => e.ThemeId).HasColumnName("theme_id");
            entity.Property(e => e.Locale).HasMaxLength(5).HasColumnName("locale");
            entity.Property(e => e.Name).HasMaxLength(150).HasColumnName("name");
            entity.Property(e => e.Description).HasColumnName("description");
            entity.Property(e => e.Source).HasMaxLength(20).HasColumnName("source");
            entity.HasOne<Theme>().WithMany(t => t.Translations).HasForeignKey(e => e.ThemeId);
        });

        modelBuilder.Entity<RouteTranslation>(entity =>
        {
            entity.ToTable("route_translations");
            entity.HasKey(e => new { e.RouteId, e.Locale }).HasName("pk_route_translations");
            entity.Property(e => e.RouteId).HasColumnName("route_id");
            entity.Property(e => e.Locale).HasMaxLength(5).HasColumnName("locale");
            entity.Property(e => e.Title).HasMaxLength(200).HasColumnName("title");
            entity.Property(e => e.Subtitle).HasMaxLength(250).HasColumnName("subtitle");
            entity.Property(e => e.Description).HasColumnName("description");
            entity.Property(e => e.Source).HasMaxLength(20).HasColumnName("source");
            entity.HasOne<ThemeTrail.Api.Models.Route>().WithMany(r => r.Translations).HasForeignKey(e => e.RouteId);
        });

        modelBuilder.Entity<PlaceTranslation>(entity =>
        {
            entity.ToTable("place_translations");
            entity.HasKey(e => new { e.PlaceId, e.Locale }).HasName("pk_place_translations");
            entity.Property(e => e.PlaceId).HasColumnName("place_id");
            entity.Property(e => e.Locale).HasMaxLength(5).HasColumnName("locale");
            entity.Property(e => e.Name).HasMaxLength(200).HasColumnName("name");
            entity.Property(e => e.NameSource).HasMaxLength(20).HasColumnName("name_source");
            entity.Property(e => e.Description).HasColumnName("description");
            entity.Property(e => e.DescriptionSource).HasMaxLength(20).HasColumnName("description_source");
            entity.HasOne<Place>().WithMany(p => p.Translations).HasForeignKey(e => e.PlaceId);
        });
    }
}
