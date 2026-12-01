using System.Web.Mvc;

namespace Mvc5Site.Controllers
{
    public class HomeController : Controller
    {
        [HttpGet]
        public ActionResult Index() => View();
    }
}
