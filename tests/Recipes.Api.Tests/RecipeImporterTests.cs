namespace Recipes.Api.Tests;

public class RecipeImporterTests
{
    private static readonly Uri Page = new("https://www.example.lt/receptas/guliasas-65757");

    private static string Html(string jsonLd) =>
        $"""<html><head><script type="application/ld+json">{jsonLd}</script></head><body>…</body></html>""";

    // The real data from lamaistas.lt (Tradicinis guliašas), trimmed to the fields we read.
    private const string Lamaistas = """
        {
          "@context": "https://schema.org/",
          "@type": "Recipe",
          "name": "Tradicinis kiaulienos guliašas",
          "image": "https://www.lamaistas.lt/uploads/modules/recipes/without-watermark/33252.jpg",
          "recipeYield": "6",
          "recipeCategory": "daržovės, raudona mėsa, karšti patiekalai",
          "recipeIngredient": ["500 gramų kiaulienos kumpio", "200 mililitrų sultinio", "1 vienetas morkų"],
          "recipeInstructions": "1. Morką supjaustyti plonais griežinėliais, svogūną pusžiedžiais. Kiaulienos kumpį supjaustyti kąsnio dydžio gabalėliais.2. Keptuvėje su aliejumi apkepkite morką ir svogūną. Dėkite į puodą ir užpilkite stikline sultinio.3. Keptuvėje apkepkite kąsniais pjaustytą kiaulienos kumpį.4. Apkeptą kiaulieną dėkite į puodą su daržovėmis. Berkite mėgstamų prieskonių ir troškinkite, uždengę, ant silpnesnės kaitros apie 30 min.5. Nusemkite pusę stiklinės skysčių ir pravėsinkite. Tada berkite šaukštą miltų, sudėkite pomidorų padažą, išmaišykite. Šį padažą supilkite į guliašą. Pavirkite dar 5 minutes.6. Patiekite su bulvių koše ir raugintais agurkais."
        }
        """;

    [Fact]
    public void Reads_lamaistas_recipe()
    {
        var draft = RecipeImporter.Parse(Html(Lamaistas), Page);

        Assert.NotNull(draft);
        Assert.Equal("Tradicinis kiaulienos guliašas", draft.Title);
        Assert.Equal(["500 gramų kiaulienos kumpio", "200 mililitrų sultinio", "1 vienetas morkų"], draft.Ingredients);
        Assert.Equal(6, draft.Servings);
        Assert.Equal(["daržovės", "raudona mėsa", "karšti patiekalai"], draft.SuggestedTags);
        Assert.Equal("https://www.lamaistas.lt/uploads/modules/recipes/without-watermark/33252.jpg", draft.ImageUrl);
        Assert.Equal(Page.ToString(), draft.SourceUrl);
    }

    [Fact]
    public void Splits_numbered_steps_that_run_together()
    {
        var draft = RecipeImporter.Parse(Html(Lamaistas), Page)!;

        Assert.Equal(6, draft.Steps.Count);
        Assert.Equal("Morką supjaustyti plonais griežinėliais, svogūną pusžiedžiais. Kiaulienos kumpį supjaustyti kąsnio dydžio gabalėliais.", draft.Steps[0]);
        Assert.Equal("Keptuvėje su aliejumi apkepkite morką ir svogūną. Dėkite į puodą ir užpilkite stikline sultinio.", draft.Steps[1]);
        Assert.EndsWith("ant silpnesnės kaitros apie 30 min.", draft.Steps[3]); // "min.5." split after the dot
        Assert.Equal("Patiekite su bulvių koše ir raugintais agurkais.", draft.Steps[5]);
    }

    [Fact]
    public void Numbers_inside_a_step_do_not_split_it()
    {
        var draft = RecipeImporter.Parse(Html("""
            { "@type": "Recipe", "name": "x", "recipeIngredient": ["a"],
              "recipeInstructions": "Add 2 eggs. Bake at 180 C for 25 min." }
            """), Page)!;

        Assert.Equal(["Add 2 eggs. Bake at 180 C for 25 min."], draft.Steps);
    }

    [Fact]
    public void Reads_HowToStep_and_HowToSection_lists()
    {
        var draft = RecipeImporter.Parse(Html("""
            { "@type": "Recipe", "name": "Blynai", "recipeIngredient": ["Miltai"],
              "recipeInstructions": [
                { "@type": "HowToSection", "name": "Tešla", "itemListElement": [
                  { "@type": "HowToStep", "text": "Sumaišykite miltus." },
                  { "@type": "HowToStep", "text": "Įmuškite kiaušinius." } ] },
                { "@type": "HowToStep", "name": "Kepkite" },
                "Patiekite."
              ] }
            """), Page)!;

        Assert.Equal(["Sumaišykite miltus.", "Įmuškite kiaušinius.", "Kepkite", "Patiekite."], draft.Steps);
    }

    [Fact]
    public void Splits_html_steps_into_paragraphs_and_drops_their_numbers()
    {
        var draft = RecipeImporter.Parse(Html("""
            { "@type": "Recipe", "name": "x",
              "recipeInstructions": "<p>1) Cut the <b>onion</b>.</p><p>Step 2: Fry it until golden.</p>" }
            """), Page)!;

        Assert.Equal(["Cut the onion.", "Fry it until golden."], draft.Steps);
    }

    [Fact]
    public void Finds_the_recipe_inside_a_graph_with_an_array_type()
    {
        var draft = RecipeImporter.Parse(Html("""
            { "@context": "https://schema.org", "@graph": [
              { "@type": "WebPage", "name": "Not this" },
              { "@type": ["Recipe", "NewsArticle"], "name": "Cepelinai", "recipeIngredient": ["Bulvės"] } ] }
            """), Page);

        Assert.Equal("Cepelinai", draft?.Title);
    }

    [Fact]
    public void Skips_broken_json_and_reads_the_next_block()
    {
        var html = """
            <script type="application/ld+json">{ this is not json </script>
            <script type="application/ld+json">{ "@type": "Recipe", "name": "Šaltibarščiai", "recipeIngredient": ["Burokėliai"] }</script>
            """;

        Assert.Equal("Šaltibarščiai", RecipeImporter.Parse(html, Page)?.Title);
    }

    [Theory]
    [InlineData("\"4\"", 4)]
    [InlineData("\"4 porcijos\"", 4)]
    [InlineData("""["6", "6 servings"]""", 6)]
    [InlineData("8", 8)]          // a JSON number
    [InlineData("\"0\"", null)]
    [InlineData("\"daug\"", null)]
    public void Reads_servings_from_yield(string yieldJson, int? expected)
    {
        var draft = RecipeImporter.Parse(Html($$"""{ "@type": "Recipe", "name": "x", "recipeYield": {{yieldJson}} }"""), Page);

        Assert.Equal(expected, draft?.Servings);
    }

    [Theory]
    [InlineData("""{ "url": "https://cdn.example.lt/a.jpg" }""", "https://cdn.example.lt/a.jpg")]
    [InlineData("""["https://cdn.example.lt/a.jpg", "https://cdn.example.lt/b.jpg"]""", "https://cdn.example.lt/a.jpg")]
    [InlineData("\"/uploads/a.jpg\"", "https://www.example.lt/uploads/a.jpg")]
    [InlineData("\"javascript:alert(1)\"", null)]
    public void Reads_image_in_its_different_shapes(string imageJson, string? expected)
    {
        var draft = RecipeImporter.Parse(Html($$"""{ "@type": "Recipe", "name": "x", "image": {{imageJson}} }"""), Page);

        Assert.Equal(expected, draft?.ImageUrl);
    }

    [Fact]
    public void Decodes_html_entities_and_strips_tags()
    {
        var draft = RecipeImporter.Parse(Html("""
            { "@type": "Recipe", "name": "Mama&#39;s &amp;quot;Napoleonas&amp;quot;",
              "recipeIngredient": ["<b>200 g</b>   sviesto", "&nbsp;"] }
            """), Page)!;

        Assert.Equal("Mama's \"Napoleonas\"", draft.Title);
        Assert.Equal(["200 g sviesto"], draft.Ingredients); // the blank line is dropped
    }

    [Fact]
    public void Page_without_recipe_data_returns_null()
    {
        Assert.Null(RecipeImporter.Parse("<html><body><h1>Guliašas</h1></body></html>", Page));
        Assert.Null(RecipeImporter.Parse(Html("""{ "@type": "Article", "name": "Not a recipe" }"""), Page));
        Assert.Null(RecipeImporter.Parse(Html("""{ "@type": "Recipe", "name": "  " }"""), Page)); // no title
    }
}
