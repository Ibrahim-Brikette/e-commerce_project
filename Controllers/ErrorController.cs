using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace e_commerce.Controllers;

/// <summary>
/// Friendly error pages for the website (not the API, which answers JSON).
/// Program.cs sends every empty error response of a page here ("/error/404", "/error/403"...),
/// and in Production also unexpected exceptions ("/error/500"). The original status code is kept.
/// </summary>
[AllowAnonymous]
[ApiExplorerSettings(IgnoreApi = true)]
public class ErrorController : Controller
{
    // Any method: the error page is replayed with the method of the failed request (a POST form that failed shows it too)
    [Route("/error/{code:int}")]
    [IgnoreAntiforgeryToken]
    [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
    public IActionResult Show(int code)
    {
        // Opened directly (not re-executed after an error): answer with that code too
        if (HttpContext.Features.Get<Microsoft.AspNetCore.Diagnostics.IStatusCodeReExecuteFeature>() is null
            && HttpContext.Features.Get<Microsoft.AspNetCore.Diagnostics.IExceptionHandlerPathFeature>() is null)
            Response.StatusCode = code is >= 400 and <= 599 ? code : 404;

        return View("~/Views/Error/Show.cshtml", code);
    }
}
