using LabAlert;
using Microsoft.Extensions.Configuration;

namespace LabAlert.Api.Tests;

[TestFixture]
public class ResultStoreTests
{
    private static ResultStore CreateStoreWithoutConnectionString()
    {
        var config = new ConfigurationBuilder().Build();
        return new ResultStore(config);
    }

    [Test]
    public void SaveAsync_MissingConnectionString_ThrowsInvalidOperationException()
    {
        var store = CreateStoreWithoutConnectionString();
        var results = new[]
        {
            new LabResult("P1", "Jane Doe", "ICU", "ORD1", "CBC", "WBC", "White Blood Cell", "14.5", "10*3/uL", "4.5-11.0", "H", "Abnormal")
        };

        var ex = Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.SaveAsync(results, CancellationToken.None));

        Assert.That(ex?.Message, Is.EqualTo("Set ConnectionStrings__LabAlert."));
    }

    [Test]
    public void GetFlaggedAsync_MissingConnectionString_ThrowsInvalidOperationException()
    {
        var store = CreateStoreWithoutConnectionString();

        var ex = Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.GetFlaggedAsync(null, null, CancellationToken.None));

        Assert.That(ex?.Message, Is.EqualTo("Set ConnectionStrings__LabAlert."));
    }

    [Test]
    public void AcknowledgeAsync_MissingConnectionString_ThrowsInvalidOperationException()
    {
        var store = CreateStoreWithoutConnectionString();

        var ex = Assert.ThrowsAsync<InvalidOperationException>(() =>
            store.AcknowledgeAsync(1, CancellationToken.None));

        Assert.That(ex?.Message, Is.EqualTo("Set ConnectionStrings__LabAlert."));
    }
}
