using System.Collections;
using Core.Dto.Response;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Words.Core.Dto.Response;

namespace Api.Filters;

/// <summary>
/// Who submitted or edited an entry is stored as an email address. Callers who aren't signed in get
/// entries without those fields; signed-in dashboard users keep them. Applied to every controller, so a
/// new endpoint that returns these DTOs is covered without opting in.
/// </summary>
public sealed class HideAuditFieldsFromAnonymousFilter : IResultFilter
{
    public void OnResultExecuting(ResultExecutingContext context)
    {
        if (context.HttpContext.User.Identity?.IsAuthenticated == true
            || context.Result is not ObjectResult { Value: { } value } result)
        {
            return;
        }

        if (value is IEnumerable items and not string)
        {
            // A lazy sequence (e.g. Ok(entries.Select(...))) would be enumerated again by the serializer,
            // producing fresh DTOs with the emails; materialize it so what gets cleared is what gets written.
            if (items is not ICollection)
            {
                var materialized = Materialize(items);
                result.Value = materialized;
                result.DeclaredType = materialized.GetType();
                items = materialized;
            }

            foreach (var item in items)
            {
                Clear(item);
            }
        }
        else
        {
            Clear(value);
        }
    }

    public void OnResultExecuted(ResultExecutedContext context)
    {
    }

    // Keeps the element type (List<WordEntryDto>, not List<object>) so the response is written the same way.
    private static IList Materialize(IEnumerable items)
    {
        var elementType = items.GetType().GetInterfaces()
            .FirstOrDefault(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IEnumerable<>))
            ?.GetGenericArguments()[0] ?? typeof(object);
        var list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(elementType))!;
        foreach (var item in items)
        {
            list.Add(item);
        }
        return list;
    }

    private static void Clear(object? item)
    {
        switch (item)
        {
            case WordEntryDto word:
                word.SubmittedBy = null;
                word.UpdatedBy = null;
                word.Publishers = null!;
                word.Modifiers = null!;
                word.Unpublishers = null!;
                word.SoftDeletion = null;
                break;
            case WordEntryMiniDto miniWord:
                miniWord.SubmittedBy = null;
                break;
            case NameEntryDto name:
                name.SubmittedBy = null;
                break;
            case NameEntryMiniDto miniName:
                miniName.SubmittedBy = null;
                break;
        }
    }
}
