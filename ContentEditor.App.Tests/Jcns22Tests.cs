using System.Buffers.Binary;
using ReeLib;
using ReeLib.Common;
using ReeLib.Jcns22;

namespace ContentEditor.App.Tests;

public class Jcns22Tests
{
    private static byte[] EmptyFile()
    {
        var bytes = new byte[192];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, 22);
        BinaryPrimitives.WriteUInt32LittleEndian(bytes.AsSpan(4), JcnsFile.Magic);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(16), 48);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(32), 64);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(48), 15);
        BinaryPrimitives.WriteInt64LittleEndian(bytes.AsSpan(64), 80);
        return bytes;
    }

    private static Jcns22Data Read(byte[] bytes) =>
        Jcns22Data.Read(new FileHandler(new MemoryStream(bytes)));

    [Test]
    public void UnchangedFileIsPreserved()
    {
        var bytes = EmptyFile();
        Assert.That(Read(bytes).Write(), Is.EqualTo(bytes));
    }

    [Test]
    public void AddedAndRenamedUtf16RecordsRoundTrip()
    {
        var file = Read(EmptyFile());
        var constraint = new Constraint22 { Name = "Сустав_肩", Property = "Свойство" };
        constraint.Sources.Add(new ConstraintSource22 { Name = "Источник_肩" });
        file.Constraints.Add(constraint);
        var reopened = Read(file.Write());
        Assert.That(reopened.Constraints, Has.Count.EqualTo(1));
        var result = reopened.Constraints[0];
        Assert.That(result.Name, Is.EqualTo(constraint.Name));
        Assert.That(result.Hash, Is.EqualTo(MurMur3HashUtils.GetHash(constraint.Name)));
        Assert.That(result.Property, Is.EqualTo(constraint.Property));
        Assert.That(result.Sources[0].Name, Is.EqualTo("Источник_肩"));
        result.Sources[0].Name = "Другой";
        var edited = Read(reopened.Write()).Constraints[0].Sources[0];
        Assert.That(edited.Hash, Is.EqualTo(MurMur3HashUtils.GetHash("Другой")));
    }
}
