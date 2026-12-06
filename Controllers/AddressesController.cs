using e_commerce.Models.DTOs;
using e_commerce.Models.Entities;
using e_commerce.Services;
using Microsoft.AspNetCore.Mvc;

namespace e_commerce.Controllers;

/// <summary>
/// The logged-in user's shipping addresses (login required).
/// The first address becomes the default; there is always exactly one default while addresses exist.
/// Orders keep their own copy of the address, so editing or deleting an address never changes past orders.
/// </summary>
[Route("api/addresses")]
public class AddressesController : UserApiController
{
    private readonly IAddressService _addresses;

    public AddressesController(IAddressService addresses) => _addresses = addresses;

    /// <summary>GET /api/addresses: my addresses, the default first.</summary>
    [HttpGet]
    public async Task<List<AddressDto>> GetAll() =>
        (await _addresses.GetUserAddressesAsync(UserId)).Select(Map).ToList();

    /// <summary>GET /api/addresses/{id}: one of my addresses. 404 if not mine or not found.</summary>
    [HttpGet("{id:int}")]
    public async Task<ActionResult<AddressDto>> GetById(int id)
    {
        var address = await _addresses.GetAsync(UserId, id);
        return address is null ? NotFound() : Map(address);
    }

    /// <summary>
    /// POST /api/addresses: add an address.
    /// Body: { "street": "12 Rue X", "city": "Tunis", "postalCode": "1000", "country": "Tunisia", "isDefault": false }
    /// Returns 201 with the new address.
    /// </summary>
    [HttpPost]
    public async Task<ActionResult<AddressDto>> Create(AddressRequest req)
    {
        var created = await _addresses.AddAsync(UserId, ToEntity(req));
        return CreatedAtAction(nameof(GetById), new { id = created.Id }, Map(created));
    }

    /// <summary>
    /// PUT /api/addresses/{id}: edit an address (same body as POST).
    /// "isDefault": true also makes it the default.
    /// </summary>
    [HttpPut("{id:int}")]
    public async Task<ActionResult<AddressDto>> Update(int id, AddressRequest req)
    {
        if (!await _addresses.UpdateAsync(UserId, id, ToEntity(req))) return NotFound();
        if (req.IsDefault) await _addresses.SetDefaultAsync(UserId, id);
        return Map((await _addresses.GetAsync(UserId, id))!);
    }

    /// <summary>DELETE /api/addresses/{id}: delete an address. If it was the default, another one becomes the default.</summary>
    [HttpDelete("{id:int}")]
    public async Task<IActionResult> Delete(int id) =>
        await _addresses.DeleteAsync(UserId, id) ? NoContent() : NotFound();

    /// <summary>POST /api/addresses/{id}/default: make this address the default one.</summary>
    [HttpPost("{id:int}/default")]
    public async Task<IActionResult> SetDefault(int id) =>
        await _addresses.SetDefaultAsync(UserId, id) ? NoContent() : NotFound();

    private static Adress ToEntity(AddressRequest r) => new()
    {
        Street = string.IsNullOrWhiteSpace(r.Street) ? null : r.Street.Trim(),
        City = r.City.Trim(),
        PostalCode = r.PostalCode.Trim(),
        Country = r.Country.Trim(),
        IsDefault = r.IsDefault
    };

    private static AddressDto Map(Adress a) => new(a.Id, a.Street, a.City, a.PostalCode, a.Country, a.IsDefault);
}
