using System;
using System.Linq;
using System.Threading.Tasks;
using Coflnet.Sky.Subscriptions.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using NUnit.Framework;

namespace Coflnet.Sky.Subscriptions.Controllers;

public class SubscriptionControllerTests
{
    [TestCase(3)]
    [TestCase(10)]
    public async Task ConcurrentCreatesRespectTheAccountLimit(int limit)
    {
        var connection = Environment.GetEnvironmentVariable("TEST_SUBSCRIPTIONS_MARIADB");
        if (string.IsNullOrEmpty(connection))
            Assert.Ignore("Set TEST_SUBSCRIPTIONS_MARIADB to an empty disposable MariaDB database.");

        var options = new DbContextOptionsBuilder<SubsDbContext>()
            .UseMySql(connection, ServerVersion.AutoDetect(connection), o => o.EnableRetryOnFailure()).Options;
        await using var db = new SubsDbContext(options);
        await db.Database.EnsureCreatedAsync();
        var account = Guid.NewGuid().ToString();
        async Task<ActionResult<Subscription>> Create(string owner, int? cap = null, bool retry = false)
        {
            await using var context = new SubsDbContext(options);
            context.SavedChanges += (_, _) =>
            {
                if (!retry)
                    return;
                retry = false;
                throw new TimeoutException("Transient failure after generating the listener ID, before commit.");
            };
            var controller = new SubscriptionController(NullLogger<SubscriptionController>.Instance, context,
                new SubscribeEngine(null, null, null, null));
            return await controller.AddSubscription(owner, new Subscription { TopicId = "COAL" }, cap);
        }

        var results = await Task.WhenAll(Enumerable.Range(0, limit + 2).Select(_ => Create(account, limit)));
        Assert.That(results.Count(r => r.Result is ConflictResult), Is.EqualTo(2));
        Assert.That(await db.Subscriptions.CountAsync(s => s.User.ExternalId == account), Is.EqualTo(limit));
        Assert.That((await Create(Guid.NewGuid().ToString(), limit)).Value, Is.Not.Null);
        var retried = (await Create(account, retry: true)).Value;
        Assert.That(retried, Is.Not.Null);
        Assert.That(await db.Subscriptions.CountAsync(s => s.User.ExternalId == account), Is.EqualTo(limit + 1));
    }
}
