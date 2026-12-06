using e_commerce.Models.DTOs;
using e_commerce.Models.DTOs.Auth;
using e_commerce.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace e_commerce.Controllers;

/// <summary>
/// Product photos. Listing is public; changing photos needs Permissions.Products.Edit.
/// Files are stored in wwwroot/uploads/products/ with a random name and served as static files:
/// put the returned "url" (e.g. /uploads/products/3f9c....webp) in an img src.
/// Rules: JPG, PNG or WebP (checked on the real content), 5 MB max per file, 10 photos max per product.
/// </summary>
[ApiController]
[Route("api/products/{productId:guid}/images")]
public class ProductImagesController : ControllerBase
{
    private readonly IProductImageService _images;

    public ProductImagesController(IProductImageService images) => _images = images;

    /// <summary>GET /api/products/{productId}/images: the product's photos, main photo first, then in display order.</summary>
    [HttpGet]
    [AllowAnonymous]
    public Task<List<ProductImageDto>> GetAll(Guid productId) => _images.GetAsync(productId);

    /// <summary>
    /// POST /api/products/{productId}/images: upload one or more photos. Permission: Products.Edit.
    /// Body: multipart/form-data with one or more "files" fields (the image files) and an optional "altText" field.
    /// The first photo of a product becomes its main photo. Returns the created images.
    /// </summary>
    [HttpPost]
    [Authorize(Policy = Permissions.Products.Edit)]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(ProductImageService.MaxImagesPerProduct * ProductImageService.MaxFileBytes + 1_048_576)]
    [RequestFormLimits(MultipartBodyLengthLimit = ProductImageService.MaxImagesPerProduct * ProductImageService.MaxFileBytes + 1_048_576)]
    public async Task<ActionResult<List<ProductImageDto>>> Upload(Guid productId, [FromForm] List<IFormFile> files, [FromForm] string? altText)
    {
        var created = await _images.UploadAsync(productId, files, altText);
        return StatusCode(StatusCodes.Status201Created, created);
    }

    /// <summary>DELETE /api/products/{productId}/images/{imageId}: delete a photo (row and file). If it was the main photo, the next one becomes main.</summary>
    [HttpDelete("{imageId:guid}")]
    [Authorize(Policy = Permissions.Products.Edit)]
    public async Task<IActionResult> Delete(Guid productId, Guid imageId)
    {
        await _images.DeleteAsync(productId, imageId);
        return NoContent();
    }

    /// <summary>PUT /api/products/{productId}/images/{imageId}/main: make this the main photo (shown in product lists).</summary>
    [HttpPut("{imageId:guid}/main")]
    [Authorize(Policy = Permissions.Products.Edit)]
    public async Task<IActionResult> SetMain(Guid productId, Guid imageId)
    {
        await _images.SetMainAsync(productId, imageId);
        return NoContent();
    }

    /// <summary>
    /// PUT /api/products/{productId}/images/order: set the display order.
    /// Body: { "imageIds": ["id-shown-first", "id-shown-second", ...] } with every image id of the product exactly once.
    /// </summary>
    [HttpPut("order")]
    [Authorize(Policy = Permissions.Products.Edit)]
    public async Task<IActionResult> Reorder(Guid productId, ImageOrderRequest req)
    {
        await _images.ReorderAsync(productId, req.ImageIds);
        return NoContent();
    }

    /// <summary>PUT /api/products/{productId}/images/{imageId}/alt-text: change the photo description. Body: { "altText": "Blue tee, front" }.</summary>
    [HttpPut("{imageId:guid}/alt-text")]
    [Authorize(Policy = Permissions.Products.Edit)]
    public async Task<IActionResult> UpdateAltText(Guid productId, Guid imageId, ImageAltTextRequest req)
    {
        await _images.UpdateAltTextAsync(productId, imageId, req.AltText);
        return NoContent();
    }
}
