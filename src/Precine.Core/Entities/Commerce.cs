namespace Precine.Core.Entities;
public sealed class Promotion { public long Id {get;set;} public string Name {get;set;}=""; public decimal DiscountPercent {get;set;} public DateOnly StartsOn {get;set;} public DateOnly EndsOn {get;set;} public long Revision {get;set;}=1; }
public sealed class PromotionMovie { public long PromotionId {get;set;} public long MovieId {get;set;} }
public sealed class FoodCategory { public long Id {get;set;} public string Name {get;set;}=""; public long Revision {get;set;}=1; }
public sealed class FoodItem { public long Id {get;set;} public long CategoryId {get;set;} public string Name {get;set;}=""; public string Description {get;set;}=""; public string ImagePath {get;set;}=""; public decimal Price {get;set;} public bool IsHidden {get;set;} public bool IsDeleted {get;set;} public long Revision {get;set;}=1; }
public sealed class BookingCartItem { public Guid SessionId {get;set;} public long ItemId {get;set;} public int Quantity {get;set;} }
public sealed class SaleFoodItem { public long Id {get;set;} public Guid SaleId {get;set;} public long ItemId {get;set;} public long CategoryId {get;set;} public string CategoryName {get;set;}=""; public string Name {get;set;}=""; public string Description {get;set;}=""; public string ImagePath {get;set;}=""; public decimal UnitPrice {get;set;} public int Quantity {get;set;} public decimal Amount {get;set;} }
