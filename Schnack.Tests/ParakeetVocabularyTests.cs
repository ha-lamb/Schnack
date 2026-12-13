using Schnack.Services.Internal;

namespace Schnack.Tests;

public class ParakeetVocabularyTests
{
    [Fact]
    public void Hotwords_ColonInTerm_Replaced() =>
        Assert.Equal(["a b", "Antenne"], ParakeetVocabulary.Hotwords(["a:b", " Antenne ", ""], Tokens));

    // Ein nicht kodierbarer Begriff schaltet in sherpa-onnx das ganze Vokabular ab.
    [Fact]
    public void Hotwords_TermWithUnknownCharacter_Dropped() =>
        Assert.Equal(["Antenne"], ParakeetVocabulary.Hotwords(["a@b", "Antenne", "🙂"], Tokens));

    private static readonly string[] Tokens = ["<unk> 0", "▁A 1", "pte 2", "an 3", "a 4", "b 5", "<blk> 6"];

    [Fact]
    public void BpeVocab_SkipsBlankAndNegatesId() =>
        Assert.Equal(["▁the\t-5"], ParakeetVocabulary.BpeVocab(["▁the 5", "<blk> 8192"]));
}
