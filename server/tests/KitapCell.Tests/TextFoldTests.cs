using KitapCell.Domain;

namespace KitapCell.Tests;

public sealed class TextFoldTests
{
    [Theory]
    [InlineData("Kürk Mantolu Madonna", "kurk mantolu madonna")]
    [InlineData("İNCE MEMED", "ince memed")]
    [InlineData("ISPARTA", "isparta")]
    [InlineData("Şeker Portakalı", "seker portakali")]
    [InlineData("Ağaçlar, Çiçekler & Göğ!", "agaclar cicekler gog")]
    [InlineData("José Mauro de Vasconcelos", "jose mauro de vasconcelos")]
    [InlineData("  ", "")]
    [InlineData(null, "")]
    public void Folds_turkish_and_accented_text(string? input, string expected) =>
        Assert.Equal(expected, TextFold.Fold(input));

    [Fact]
    public void Work_search_text_includes_authors()
    {
        var work = new Work
        {
            Title = "Kürk Mantolu Madonna",
            Authors = [new WorkAuthor { Author = new Author { Name = "Sabahattin Ali", SortName = "Ali, Sabahattin" } }]
        };
        work.RefreshSearchText();
        Assert.Equal("kurk mantolu madonna sabahattin ali", work.SearchText);
    }
}
