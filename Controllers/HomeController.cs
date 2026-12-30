using System.Diagnostics;
using APInvoice.Dashboard.Models;
using Microsoft.AspNetCore.Mvc;

namespace APInvoice.Dashboard.Controllers;

public class HomeController : Controller
{
    public IActionResult Index() => RedirectToAction("Index", "Invoice");

    [IgnoreAntiforgeryToken, ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
    public IActionResult Error()
    {
        Response.StatusCode = 500;
        return View(new ErrorViewModel { RequestId = Activity.Current?.Id ?? HttpContext.TraceIdentifier });
    }
}
