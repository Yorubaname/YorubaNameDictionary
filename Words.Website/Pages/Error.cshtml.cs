using Application.Services.MultiLanguage;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.Extensions.Localization;
using Words.Website.Pages.Shared;
using Words.Website.Resources;

namespace Words.Website.Pages
{
    /// <summary>
    /// Shown in place of any response that failed without a page of its own. It must not call the API,
    /// because the API being down is one of the reasons it is shown.
    /// </summary>
    // A failed POST is re-executed here as a POST, which would otherwise be rejected for lacking a token.
    [IgnoreAntiforgeryToken]
    public class ErrorModel(IStringLocalizer<Messages> localizer, ILanguageService languageService) :
        BasePageModel(localizer, languageService)
    {
        public int Code { get; private set; }

        public bool IsNotFound => Code == StatusCodes.Status404NotFound;

        // Not OnGet: the page is re-executed with the failed request's own method.
        public override void OnPageHandlerExecuting(PageHandlerExecutingContext context)
        {
            base.OnPageHandlerExecuting(context);

            var code = int.Parse((string)RouteData.Values["code"]!);
            // Opening /Error/200 directly isn't an error, just an address that doesn't exist.
            Code = code is >= 400 and <= 599 ? code : StatusCodes.Status404NotFound;
            Response.StatusCode = Code;
        }
    }
}
