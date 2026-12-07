using e_commerce.Exceptions;
using e_commerce.Infrastructure;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace e_commerce.Areas.Manage.Controllers;

// Shared by every /Manage page controller:
//   - Area "Manage": URLs are /Manage/{controller}/{action}
//   - only users with at least one management permission get in (each page then asks for its own)
//   - every form is protected against CSRF
//   - small helpers for the green/red message at the top of the page and for service errors
[Area("Manage")]
[Authorize(Policy = ManagePolicies.Any)]
[AutoValidateAntiforgeryToken]
public abstract class ManageControllerBase : Controller
{
    private const string FlashSuccess = "ManageSuccess";
    private const string FlashError = "ManageError";

    protected void Success(string message) => TempData[FlashSuccess] = message;
    protected void Error(string message) => TempData[FlashError] = message;

    protected bool Can(string permission) => ManagePolicies.HasAny(User, permission);

    // Redirects stay inside /Manage. Without the area, a name like "Create" or "Delete" could be
    // matched to the API controller with the same name (/api/categories) instead of this page.
    public override RedirectToActionResult RedirectToAction(string? actionName, string? controllerName, object? routeValues, string? fragment)
    {
        var values = new RouteValueDictionary(routeValues);
        if (!values.ContainsKey("area")) values["area"] = "Manage";
        return base.RedirectToAction(actionName, controllerName, values, fragment);
    }

    // Runs a service call. Rule errors (duplicate name, "still has products", bad value...) come back
    // as a message instead of an error page: in ModelState (form pages) or as a red message (redirects).
    protected async Task<bool> TryAsync(Func<Task> action, bool toModelState = false)
    {
        try
        {
            await action();
            return true;
        }
        catch (Exception ex) when (ex is ArgumentException or BusinessRuleException or NotFoundException or ForbiddenException)
        {
            if (toModelState) ModelState.AddModelError(string.Empty, ex.Message);
            else Error(ex.Message);
            return false;
        }
        catch (Services.Payments.PaymentProviderException)
        {
            // Stripe could not be reached (e.g. while closing the payment page of an order being cancelled)
            const string message = "The payment service could not be reached. Nothing was changed: please try again in a moment.";
            if (toModelState) ModelState.AddModelError(string.Empty, message);
            else Error(message);
            return false;
        }
    }
}
