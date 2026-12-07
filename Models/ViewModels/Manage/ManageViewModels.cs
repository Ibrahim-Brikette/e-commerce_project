using System.ComponentModel.DataAnnotations;
using e_commerce.Models.DTOs;
using e_commerce.Models.Entities;
using e_commerce.Models.Entities.Enums;

namespace e_commerce.Models.ViewModels.Manage;

// Forms of the /Manage pages. As on the account pages, every rule is checked in the browser
// (jQuery Validation) and again on the server. Rules that depend on the category's product type
// (e.g. "material is required for clothing") are checked on the server in the controller.

// ---------- Categories and brands ----------

public class CategoryFormViewModel
{
    public Guid? Id { get; set; }

    [Required(ErrorMessage = "Name is required.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "Name must be 2 to 100 characters.")]
    public string Name { get; set; } = string.Empty;

    [StringLength(500, ErrorMessage = "Description can be at most 500 characters.")]
    public string? Description { get; set; }

    [Required(ErrorMessage = "Choose a product type.")]
    [Display(Name = "Product type")]
    public ProductType ProductType { get; set; } = ProductType.Other;
}

public class BrandFormViewModel
{
    public Guid? Id { get; set; }

    [Required(ErrorMessage = "Name is required.")]
    [StringLength(100, ErrorMessage = "Name can be at most 100 characters.")]
    public string Name { get; set; } = string.Empty;
}

// ---------- Products ----------

// One row of the variants table in the "New product" form
public class VariantRowViewModel
{
    // Clothing: XS..XXL or free text (38, 40...). Fragrance: the bottle size (50 ml).
    [StringLength(20, ErrorMessage = "Size can be at most 20 characters.")]
    public string? Size { get; set; }

    [StringLength(50, ErrorMessage = "Colour can be at most 50 characters.")]
    public string? Color { get; set; }

    // Own price of this variant; empty = the product's price
    [Range(0.01, 1_000_000, ErrorMessage = "Price must be above 0.")]
    public decimal? Price { get; set; }

    [Range(0, 1_000_000, ErrorMessage = "Stock must be 0 or more.")]
    public int Stock { get; set; }

    [StringLength(64, ErrorMessage = "SKU can be at most 64 characters.")]
    [RegularExpression(@"^[A-Za-z0-9._\-]*$", ErrorMessage = "SKU: letters, numbers, '.', '_' and '-' only.")]
    public string? Sku { get; set; }

    public bool IsEmpty => string.IsNullOrWhiteSpace(Size) && string.IsNullOrWhiteSpace(Color)
                           && Price is null && Stock == 0 && string.IsNullOrWhiteSpace(Sku);
}

// The product form: "New product" uses everything; "Edit" uses the basics and the details
// (variants and photos of an existing product have their own small forms on the edit page).
public class ProductFormViewModel : IValidatableObject
{
    public Guid? Id { get; set; }

    [Required(ErrorMessage = "Name is required.")]
    [StringLength(200, MinimumLength = 2, ErrorMessage = "Name must be 2 to 200 characters.")]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Choose a brand.")]
    [Display(Name = "Brand")]
    public Guid? BrandId { get; set; }

    [Required(ErrorMessage = "Choose a category.")]
    [Display(Name = "Category")]
    public Guid? CategoryId { get; set; }

    [Required(ErrorMessage = "Choose who it is for.")]
    public string Gender { get; set; } = ProductGenders.Unisex;

    [Required(ErrorMessage = "Price is required.")]
    [Range(0.01, 1_000_000, ErrorMessage = "Price must be between 0.01 and 1,000,000.")]
    [Display(Name = "Price (TND)")]
    public decimal? Price { get; set; }

    [StringLength(4000, ErrorMessage = "Description can be at most 4000 characters.")]
    public string? Description { get; set; }

    [Display(Name = "Visible in the shop")]
    public bool IsActive { get; set; } = true;

    // Clothing details
    [StringLength(200, ErrorMessage = "Material can be at most 200 characters.")]
    public string? Material { get; set; }
    [StringLength(100)]
    public string? Fit { get; set; }

    // Fragrance details
    [StringLength(100)]
    [Display(Name = "Fragrance family")]
    public string? FragranceFamily { get; set; }
    [StringLength(300, ErrorMessage = "At most 300 characters.")]
    [Display(Name = "Top notes")]
    public string? TopNotes { get; set; }
    [StringLength(300, ErrorMessage = "At most 300 characters.")]
    [Display(Name = "Heart notes")]
    public string? MiddleNotes { get; set; }
    [StringLength(300, ErrorMessage = "At most 300 characters.")]
    [Display(Name = "Base notes")]
    public string? BaseNotes { get; set; }
    [StringLength(50)]
    public string? Concentration { get; set; }
    public List<string> Seasons { get; set; } = new();

    // "New product" only
    public List<VariantRowViewModel> Variants { get; set; } = new();
    public List<IFormFile> Photos { get; set; } = new();

    public IEnumerable<ValidationResult> Validate(ValidationContext validationContext)
    {
        if (Price is decimal p && decimal.Round(p, 2) != p)
            yield return new ValidationResult("A price can have at most 2 decimals.", [nameof(Price)]);
        if (!ProductGenders.All.Contains(Gender))
            yield return new ValidationResult("Choose who it is for.", [nameof(Gender)]);
        for (var i = 0; i < Variants.Count; i++)
            if (Variants[i].Price is decimal vp && decimal.Round(vp, 2) != vp)
                yield return new ValidationResult("A price can have at most 2 decimals.", [$"Variants[{i}].Price"]);
    }
}

// Everything the product form page needs besides the form itself
public class ProductPageViewModel
{
    public ProductFormViewModel Form { get; set; } = new();
    public List<CategoryDto> Categories { get; set; } = new();
    public List<BrandDto> Brands { get; set; } = new();

    // Edit page only: the saved product (variants, photos)
    public ProductDetailsDto? Product { get; set; }

    // What the current user may do (pages and buttons follow their permissions)
    public bool CanEdit { get; set; }
    public bool CanManageStock { get; set; }
    public bool CanDelete { get; set; }
    public bool IsNew => Product is null;

    public ProductType TypeOf(Guid? categoryId) =>
        Categories.FirstOrDefault(c => c.Id == categoryId)?.ProductType ?? ProductType.Other;
}

// The product table
public class ProductListViewModel
{
    public ManageProductQuery Query { get; set; } = new();
    public PagedResult<ManageProductRowDto> Result { get; set; } = new(new List<ManageProductRowDto>(), 1, 20, 0);
    public List<CategoryDto> Categories { get; set; } = new();
    public List<BrandDto> Brands { get; set; } = new();
    public bool CanCreate { get; set; }
    public bool CanEdit { get; set; }
    public bool CanManageStock { get; set; }
    public bool CanDelete { get; set; }
}

// Add one variant on the edit page
public class AddVariantViewModel
{
    [StringLength(20)] public string? Size { get; set; }
    [StringLength(50)] public string? Color { get; set; }
    [Range(0.01, 1_000_000, ErrorMessage = "Price must be above 0.")] public decimal? Price { get; set; }
    [Range(0, 1_000_000, ErrorMessage = "Stock must be 0 or more.")] public int Stock { get; set; }
    [StringLength(64)] public string? Sku { get; set; }
}

// Edit one existing variant on the edit page
public class EditVariantViewModel
{
    [StringLength(20)] public string? Size { get; set; }
    [StringLength(50)] public string? Color { get; set; }
    [Range(0.01, 1_000_000, ErrorMessage = "Price must be above 0.")] public decimal? Price { get; set; }
    [StringLength(64)] public string? Sku { get; set; }
    public bool IsActive { get; set; } = true;
}
