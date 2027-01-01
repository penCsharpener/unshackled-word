using UnshackledWord.Application.Features.Books;

namespace UnshackledWord.Application.Tests.Features.Books;

public class LibraryRulesTests
{
    private const int Creator = 7;

    [Theory]
    [InlineData(Creator, false, true)]
    [InlineData(8, false, false)]
    [InlineData(8, true, true)]
    [InlineData(Creator, true, true)]
    public void CanEdit_ShouldAllowTheCreatorAndMaintainers(int userId, bool maintainer, bool expected) =>
        LibraryRules.CanEdit(new LibraryCaller(userId, maintainer), Creator).ShouldBe(expected);

    [Theory]
    [InlineData(Creator, false, false)]
    [InlineData(Creator, true, false)]
    [InlineData(8, false, false)]
    [InlineData(8, true, true)]
    public void IsLogged_ShouldOnlyBeAMaintainerOnSomebodyElsesEntry(int userId, bool maintainer, bool expected) =>
        LibraryRules.IsLogged(new LibraryCaller(userId, maintainer), Creator).ShouldBe(expected);
}
