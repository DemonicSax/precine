using Microsoft.EntityFrameworkCore;
using Precine.Core.Entities;
namespace Precine.Infrastructure.Persistence;
public sealed partial class PrecineDbContext
{
 public DbSet<Promotion> Promotions => Set<Promotion>();
 public DbSet<PromotionMovie> PromotionMovies => Set<PromotionMovie>();
 public DbSet<FoodCategory> FoodCategories => Set<FoodCategory>();
 public DbSet<FoodItem> FoodItems => Set<FoodItem>();
 public DbSet<BookingCartItem> BookingCartItems => Set<BookingCartItem>();
 public DbSet<SaleFoodItem> SaleFoodItems => Set<SaleFoodItem>();
 private static void ConfigureCommerce(ModelBuilder m)
 {
  m.Entity<Promotion>(e=> {e.Property(x=>x.StartsOn).HasConversion(v=>v.ToDateTime(TimeOnly.MinValue),v=>DateOnly.FromDateTime(v)).HasColumnType("date");e.Property(x=>x.EndsOn).HasConversion(v=>v.ToDateTime(TimeOnly.MinValue),v=>DateOnly.FromDateTime(v)).HasColumnType("date");e.Property(x=>x.Name).HasMaxLength(200);e.Property(x=>x.DiscountPercent).HasPrecision(7,2);e.Property(x=>x.Revision).IsConcurrencyToken(); e.HasIndex(x=>new{x.StartsOn,x.EndsOn});e.ToTable("Promotions",t=>{t.HasCheckConstraint("CK_Promotion_Percent","`DiscountPercent` > 0 AND `DiscountPercent` <= 100");t.HasCheckConstraint("CK_Promotion_Dates","`EndsOn` >= `StartsOn`");});});
  m.Entity<PromotionMovie>(e=>{e.HasKey(x=>new{x.PromotionId,x.MovieId});e.HasOne<Promotion>().WithMany().HasForeignKey(x=>x.PromotionId).OnDelete(DeleteBehavior.Cascade);e.HasOne<Movie>().WithMany().HasForeignKey(x=>x.MovieId).OnDelete(DeleteBehavior.Restrict);});
  m.Entity<FoodCategory>(e=>{e.Property(x=>x.Name).HasMaxLength(100);e.Property(x=>x.Revision).IsConcurrencyToken();});
  m.Entity<FoodItem>(e=>{e.Property(x=>x.Name).HasMaxLength(200);e.Property(x=>x.Description).HasMaxLength(2000);e.Property(x=>x.ImagePath).HasMaxLength(500);e.Property(x=>x.Price).HasPrecision(14,2);e.Property(x=>x.Revision).IsConcurrencyToken();e.HasOne<FoodCategory>().WithMany().HasForeignKey(x=>x.CategoryId).OnDelete(DeleteBehavior.Restrict);e.ToTable("FoodItems",t=>t.HasCheckConstraint("CK_Food_Price","`Price` > 0"));});
  m.Entity<BookingCartItem>(e=>{e.HasKey(x=>new{x.SessionId,x.ItemId});e.HasOne<BookingSession>().WithMany().HasForeignKey(x=>x.SessionId).OnDelete(DeleteBehavior.Restrict);e.HasOne<FoodItem>().WithMany().HasForeignKey(x=>x.ItemId).OnDelete(DeleteBehavior.Restrict);e.ToTable("BookingCartItems",t=>t.HasCheckConstraint("CK_Cart_Quantity","`Quantity` BETWEEN 1 AND 99"));});
  m.Entity<SaleFoodItem>(e=>{e.Property(x=>x.Name).HasMaxLength(200);e.Property(x=>x.CategoryName).HasMaxLength(100);e.Property(x=>x.Description).HasMaxLength(2000);e.Property(x=>x.ImagePath).HasMaxLength(500);e.Property(x=>x.UnitPrice).HasPrecision(14,2);e.Property(x=>x.Amount).HasPrecision(14,2);e.HasOne<BookingSale>().WithMany().HasForeignKey(x=>x.SaleId).OnDelete(DeleteBehavior.Restrict);e.HasOne<FoodItem>().WithMany().HasForeignKey(x=>x.ItemId).OnDelete(DeleteBehavior.Restrict);e.ToTable("SaleFoodItems",t=>t.HasCheckConstraint("CK_SaleFood_Quantity","`Quantity` BETWEEN 1 AND 99"));});
  m.Entity<BookingSale>(e=>{e.Property(x=>x.TicketTotal).HasPrecision(14,2);e.Property(x=>x.FoodTotal).HasPrecision(14,2);e.Property(x=>x.PromotionName).HasMaxLength(200);e.Property(x=>x.PromotionDiscountPercent).HasPrecision(7,2);e.HasIndex(x=>new{x.CompletedAtUtc,x.Id});e.HasIndex(x=>new{x.OwnerKey,x.CompletedAtUtc,x.Id});e.ToTable("BookingSales",t=>t.HasCheckConstraint("CK_Sale_Parts","`TicketTotal` >= 0 AND `FoodTotal` >= 0 AND `Total` = `TicketTotal` + `FoodTotal`"));});
 }
}

