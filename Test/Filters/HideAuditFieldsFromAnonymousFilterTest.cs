using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using Api.Filters;
using Core.Dto.Response;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Words.Core.Dto.Response;
using Xunit;
using YorubaOrganization.Core.Entities;
using YorubaOrganization.Core.Entities.Partials;

namespace Test.Filters
{
    public class HideAuditFieldsFromAnonymousFilterTest
    {
        private const string Email = "someone@example.com";

        [Fact]
        public void Clears_word_audit_fields_for_anonymous()
        {
            var word = NewWord();

            Run(new[] { word }, signedIn: false);

            word.SubmittedBy.Should().BeNull();
            word.UpdatedBy.Should().BeNull();
            word.Publishers.Should().BeNull();
            word.Modifiers.Should().BeNull();
            word.Unpublishers.Should().BeNull();
            word.SoftDeletion.Should().BeNull();
        }

        [Fact]
        public void Clears_inside_any_enumerable()
        {
            var word = NewWord();
            var name = new NameEntryMiniDto { Name = "Ade", SubmittedBy = Email };
            var miniWord = new WordEntryMiniDto { Word = "ade", SubmittedBy = Email };

            Run(new List<WordEntryDto> { word }, signedIn: false);
            Run(new[] { name }, signedIn: false);
            Run(new[] { miniWord }, signedIn: false);

            word.SubmittedBy.Should().BeNull();
            name.SubmittedBy.Should().BeNull();
            miniWord.SubmittedBy.Should().BeNull();
        }

        [Fact]
        public void Clears_a_lazily_evaluated_sequence_as_serialized()
        {
            // An action returning Ok(entries.Select(...)) would be re-enumerated by the serializer,
            // producing fresh DTOs with the emails. The filter must clear what actually gets written.
            var source = new[] { "ade", "bola" };
            var result = new OkObjectResult(source.Select(w => NewWord()));

            Run(result, signedIn: false);

            ((IEnumerable<WordEntryDto>)result.Value!).Should().OnlyContain(w => w.SubmittedBy == null && w.Publishers == null);
        }

        [Fact]
        public void Clears_single_name_dto()
        {
            var name = new NameEntryDto { Name = "Ade", SubmittedBy = Email };

            Run(name, signedIn: false);

            name.SubmittedBy.Should().BeNull();
        }

        [Fact]
        public void Keeps_fields_for_signed_in_user()
        {
            var word = NewWord();
            var name = new NameEntryDto { Name = "Ade", SubmittedBy = Email };

            Run(new[] { word }, signedIn: true);
            Run(name, signedIn: true);

            word.SubmittedBy.Should().Be(Email);
            word.UpdatedBy.Should().Be(Email);
            word.Publishers.Should().ContainSingle();
            word.SoftDeletion!.DeletedBy.Should().Be(Email);
            name.SubmittedBy.Should().Be(Email);
        }

        private static WordEntryDto NewWord() => new()
        {
            Word = "ade",
            SubmittedBy = Email,
            UpdatedBy = Email,
            Publishers = [new AuditStamp(Email)],
            Modifiers = [new AuditStamp(Email)],
            Unpublishers = [new AuditStamp(Email)],
            SoftDeletion = new SoftDeletion { OriginalTitle = "ade", Comment = "why", DeletedBy = Email }
        };

        private static void Run(object value, bool signedIn) => Run(new OkObjectResult(value), signedIn);

        private static void Run(OkObjectResult result, bool signedIn)
        {
            var identity = signedIn
                ? new ClaimsIdentity([new Claim(ClaimTypes.Name, Email)], "BasicAuthentication")
                : new ClaimsIdentity();
            var httpContext = new DefaultHttpContext { User = new ClaimsPrincipal(identity) };
            var actionContext = new ActionContext(httpContext, new RouteData(), new ActionDescriptor());
            var context = new ResultExecutingContext(actionContext, new List<IFilterMetadata>(), result, controller: new object());

            new HideAuditFieldsFromAnonymousFilter().OnResultExecuting(context);
        }
    }
}
