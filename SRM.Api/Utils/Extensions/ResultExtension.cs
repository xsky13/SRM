using Microsoft.AspNetCore.Mvc;

namespace SRM.Api.Utils.Extensions
{
    public static class ResultExtension
    {
        public static ActionResult<T> ToActionResult<T>(this Result<T> result)
        {
            if (result.Success)
                return new OkObjectResult(result.Value);

            return new ObjectResult(new { error = result.Error }) { StatusCode = result.StatusCode };
        }

        public static ActionResult ToActionResult(this Result result)
        {
            if (result.Success)
                return new OkObjectResult(new { Success = true });

            return new ObjectResult(new { error = result.Error }) { StatusCode = result.StatusCode };
        }
    }
}
