using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore;
using ThemeTrail.Api.Models;
using Route = ThemeTrail.Api.Models.Route;

namespace ThemeTrail.Api.Data;

public partial class ThemeTrailDbContext : DbContext
{
    public ThemeTrailDbContext(DbContextOptions<ThemeTrailDbContext> options)
        : base(options)
    {
    }

    public virtual DbSet<City> Cities { get; set; }

    public virtual DbSet<Place> Places { get; set; }

    public virtual DbSet<Route> Routes { get; set; }

    public virtual DbSet<RoutePlace> RoutePlaces { get; set; }

    public virtual DbSet<Theme> Themes { get; set; }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<City>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("cities_pkey");

            entity.ToTable("cities");

            entity.HasIndex(e => new { e.Name, e.CountryCode }, "uq_city").IsUnique();

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.CountryCode)
                .HasMaxLength(2)
                .HasColumnName("country_code");
            entity.Property(e => e.Name)
                .HasMaxLength(150)
                .HasColumnName("name");
            entity.Property(e => e.NameRu)
                .HasMaxLength(150)
                .HasColumnName("name_ru");
            entity.Property(e => e.WikidataId)
                .HasMaxLength(20)
                .HasColumnName("wikidata_id");
            entity.Property(e => e.Description).HasColumnName("description");
            entity.Property(e => e.Latitude)
                .HasPrecision(9, 6)
                .HasColumnName("latitude");
            entity.Property(e => e.Longitude)
                .HasPrecision(9, 6)
                .HasColumnName("longitude");
            entity.Property(e => e.ImageUrl).HasColumnName("image_url");
            entity.Property(e => e.ImageAuthor).HasColumnName("image_author");
            entity.Property(e => e.ImageLicense)
                .HasMaxLength(100)
                .HasColumnName("image_license");
            entity.Property(e => e.ImageLicenseUrl).HasColumnName("image_license_url");
            entity.Property(e => e.ImageSourceUrl).HasColumnName("image_source_url");
        });

        modelBuilder.Entity<Place>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("places_pkey");

            entity.ToTable("places");

            entity.HasIndex(e => e.CityId, "idx_places_city_id");

            entity.HasIndex(e => new { e.CityId, e.Name, e.Address }, "uq_place").IsUnique();

            entity.HasIndex(e => e.WikidataId, "uq_place_wikidata_id").IsUnique();

            entity.Property(e => e.DataCheckedAt).HasColumnName("data_checked_at");

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.Address)
                .HasMaxLength(250)
                .HasColumnName("address");
            entity.Property(e => e.CityId).HasColumnName("city_id");
            entity.Property(e => e.Description).HasColumnName("description");
            entity.Property(e => e.ImageAlt)
                .HasMaxLength(250)
                .HasColumnName("image_alt");
            entity.Property(e => e.ImageAuthor).HasColumnName("image_author");
            entity.Property(e => e.ImageLicense)
                .HasMaxLength(100)
                .HasColumnName("image_license");
            entity.Property(e => e.ImageLicenseUrl).HasColumnName("image_license_url");
            entity.Property(e => e.ImageSourceUrl).HasColumnName("image_source_url");
            entity.Property(e => e.ImageUrl).HasColumnName("image_url");
            entity.Property(e => e.Latitude)
                .HasPrecision(9, 6)
                .HasColumnName("latitude");
            entity.Property(e => e.Longitude)
                .HasPrecision(9, 6)
                .HasColumnName("longitude");
            entity.Property(e => e.Name)
                .HasMaxLength(200)
                .HasColumnName("name");
            entity.Property(e => e.SourceUrl).HasColumnName("source_url");
            entity.Property(e => e.WikidataId)
                .HasMaxLength(20)
                .HasColumnName("wikidata_id");

            entity.HasOne(d => d.City).WithMany(p => p.Places)
                .HasForeignKey(d => d.CityId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("fk_place_city");
        });

        modelBuilder.Entity<Route>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("routes_pkey");

            entity.ToTable("routes");

            entity.HasIndex(e => e.CityId, "idx_routes_city_id");

            entity.HasIndex(e => e.ThemeId, "idx_routes_theme_id");

            entity.HasIndex(e => new { e.CityId, e.Slug }, "uq_route_slug").IsUnique();

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.CityId).HasColumnName("city_id");
            entity.Property(e => e.Description).HasColumnName("description");
            entity.Property(e => e.DistanceMeters).HasColumnName("distance_meters");
            entity.Property(e => e.DurationMinutes).HasColumnName("duration_minutes");
            entity.Property(e => e.ImageAuthor).HasColumnName("image_author");
            entity.Property(e => e.ImageLicense)
                .HasMaxLength(100)
                .HasColumnName("image_license");
            entity.Property(e => e.ImageLicenseUrl).HasColumnName("image_license_url");
            entity.Property(e => e.ImageSourceUrl).HasColumnName("image_source_url");
            entity.Property(e => e.ImageUrl).HasColumnName("image_url");
            entity.Property(e => e.Slug)
                .HasMaxLength(100)
                .HasColumnName("slug");
            entity.Property(e => e.Subtitle)
                .HasMaxLength(250)
                .HasColumnName("subtitle");
            entity.Property(e => e.ThemeId).HasColumnName("theme_id");
            entity.Property(e => e.Title)
                .HasMaxLength(200)
                .HasColumnName("title");
            entity.Property(e => e.WalkingPath)
                .HasColumnType("jsonb")
                .HasColumnName("walking_path");
            entity.Property(e => e.WalkingPathAttribution).HasColumnName("walking_path_attribution");
            entity.Property(e => e.WalkingPathSource)
                .HasMaxLength(50)
                .HasColumnName("walking_path_source");

            entity.HasOne(d => d.City).WithMany(p => p.Routes)
                .HasForeignKey(d => d.CityId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("fk_route_city");

            entity.HasOne(d => d.Theme).WithMany(p => p.Routes)
                .HasForeignKey(d => d.ThemeId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("fk_route_theme");
        });

        modelBuilder.Entity<RoutePlace>(entity =>
        {
            entity.HasKey(e => new { e.RouteId, e.PlaceId }).HasName("pk_route_places");

            entity.ToTable("route_places");

            entity.HasIndex(e => e.PlaceId, "idx_route_places_place_id");

            entity.HasIndex(e => new { e.RouteId, e.VisitOrder }, "uq_route_visit_order").IsUnique();

            entity.Property(e => e.RouteId).HasColumnName("route_id");
            entity.Property(e => e.PlaceId).HasColumnName("place_id");
            entity.Property(e => e.VisitOrder).HasColumnName("visit_order");

            entity.HasOne(d => d.Place).WithMany(p => p.RoutePlaces)
                .HasForeignKey(d => d.PlaceId)
                .OnDelete(DeleteBehavior.Restrict)
                .HasConstraintName("fk_route_place_place");

            entity.HasOne(d => d.Route).WithMany(p => p.RoutePlaces)
                .HasForeignKey(d => d.RouteId)
                .HasConstraintName("fk_route_place_route");
        });

        modelBuilder.Entity<Theme>(entity =>
        {
            entity.HasKey(e => e.Id).HasName("themes_pkey");

            entity.ToTable("themes");

            entity.HasIndex(e => e.Slug, "themes_slug_key").IsUnique();

            entity.Property(e => e.Id)
                .UseIdentityAlwaysColumn()
                .HasColumnName("id");
            entity.Property(e => e.Description).HasColumnName("description");
            entity.Property(e => e.Icon)
                .HasMaxLength(50)
                .HasColumnName("icon");
            entity.Property(e => e.Name)
                .HasMaxLength(150)
                .HasColumnName("name");
            entity.Property(e => e.Slug)
                .HasMaxLength(100)
                .HasColumnName("slug");
        });

        OnModelCreatingPartial(modelBuilder);
    }

    partial void OnModelCreatingPartial(ModelBuilder modelBuilder);
}
