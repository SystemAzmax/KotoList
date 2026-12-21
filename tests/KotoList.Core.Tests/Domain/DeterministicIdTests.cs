using KotoList.Core.Domain;

namespace KotoList.Core.Tests.Domain;

public class DeterministicIdTests
{
    [Fact]
    public void Create_RFCの名前空間と名前から_ほかの実装と同じUUIDv5を作る()
    {
        // Python の uuid.uuid5(uuid.NAMESPACE_DNS, "python.org") と同じ値
        var dns = Guid.Parse("6ba7b810-9dad-11d1-80b4-00c04fd430c8");

        DeterministicId.Create(dns, "python.org").ShouldBe(Guid.Parse("886313e1-3b8a-5372-9b90-0c9aee199e5d"));
    }

    [Fact]
    public void Create_版は5で_同じ名前なら同じ_違う名前なら違う()
    {
        var a = DeterministicId.Create(DeterministicId.KotoListNamespace, "a");

        a.Version.ShouldBe(5);
        (a.ToByteArray(bigEndian: true)[8] & 0xC0).ShouldBe(0x80); // 種類は RFC のもの（10xx）
        DeterministicId.Create(DeterministicId.KotoListNamespace, "a").ShouldBe(a);
        DeterministicId.Create(DeterministicId.KotoListNamespace, "b").ShouldNotBe(a);
    }

    [Fact]
    public void ForNextOccurrence_完了したタスクのIDの小文字の文字列から作る()
    {
        var taskId = Guid.Parse("0193F0A3-1A2B-7C3D-8E4F-5A6B7C8D9E0F");

        DeterministicId.ForNextOccurrence(taskId)
            .ShouldBe(DeterministicId.Create(DeterministicId.KotoListNamespace, "0193f0a3-1a2b-7c3d-8e4f-5a6b7c8d9e0f"));
        DeterministicId.ForNextOccurrence(taskId).ShouldNotBe(taskId);
    }

    [Fact]
    public void ForImported_タスクとリストで違うIDになる()
    {
        var task = DeterministicId.ForImportedTask("mstodo", "AAA=");
        var list = DeterministicId.ForImportedList("mstodo", "AAA=");

        task.ShouldBe(DeterministicId.Create(DeterministicId.KotoListNamespace, "mstodo:AAA="));
        list.ShouldBe(DeterministicId.Create(DeterministicId.KotoListNamespace, "mstodo-list:AAA="));
        task.ShouldNotBe(list);
    }
}
