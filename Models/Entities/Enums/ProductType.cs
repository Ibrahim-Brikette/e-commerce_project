namespace e_commerce.Models.Entities.Enums
{
    // Set on each category. It decides which details a product has and what the customer chooses:
    //   Clothing  = sizes x colours, details: material and fit
    //   Fragrance = bottle sizes (each may have its own price), details: family, notes, concentration, season
    //   Other     = one "Default" variant (or colours), no details
    // Stored as a number: Other = 0 (what existing categories become), Clothing = 1, Fragrance = 2.
    public enum ProductType
    {
        Other = 0,
        Clothing = 1,
        Fragrance = 2
    }
}
