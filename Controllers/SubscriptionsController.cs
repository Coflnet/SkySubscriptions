using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Coflnet.Sky.Subscriptions.Models;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Newtonsoft.Json;

namespace Coflnet.Sky.Subscriptions.Controllers
{
    [ApiController]
    [Route("[controller]")]
    public class SubscriptionController : ControllerBase
    {
        private readonly ILogger<SubscriptionController> logger;
        private readonly SubsDbContext db;
        private readonly SubscribeEngine subEngine;

        public SubscriptionController(ILogger<SubscriptionController> logger,
            SubsDbContext context,
            SubscribeEngine engine)
        {
            this.logger = logger;
            db = context;
            subEngine = engine;
        }

        [HttpGet]
        [Route("{userId}")]
        public async Task<User> GetOrCreate(string userId)
        {
            var user = await db.Users.Where(u => u.ExternalId == userId).Include(u => u.Subscriptions).Include(u => u.Devices).AsSplitQuery().FirstOrDefaultAsync();
            if (user == null)
            {
                user = new User() { ExternalId = userId };
                db.Users.Add(user);
                user.Subscriptions = new();
                user.Devices = new();
                await db.SaveChangesAsync();
            }
            return user;
        }

        [HttpPut]
        [Route("{userId}/device")]
        public async Task<IEnumerable<Device>> AddOrUpdateDevice(string userId, [FromBody] Device device)
        {
            var user = await GetOrCreate(userId);
            var targetDevice = user.Devices.Where(d => d.Name == device.Name).FirstOrDefault();
            if (targetDevice != null)
            {
                targetDevice.Token = device.Token;
            }
            else
                user.Devices.Add(device);
            await db.SaveChangesAsync();

            return user.Devices;
        }

        [HttpDelete]
        [Route("{userId}/device")]
        public async Task<IEnumerable<Device>> RemoveDevices(string userId)
        {
            var user = await GetOrCreate(userId);
            db.RemoveRange(user.Devices);
            return user.Devices;
        }

        /// <summary>
        /// Adds a new subscription
        /// </summary>
        /// <param name="userId"></param>
        /// <param name="subscription"></param>
        /// <param name="limit">Maximum listeners for this user. Omit for unlimited plans.</param>
        [HttpPost("{userId}/sub", Name = "SubscriptionUserIdSubPost")]
        [ProducesResponseType(typeof(Subscription), 200)]
        [ProducesResponseType(409)]
        public async Task<ActionResult<Subscription>> AddSubscription(string userId, [FromBody] Subscription subscription, [FromQuery] int? limit = null)
        {
            if (subscription.Id != 0)
                throw new Core.CoflnetException("id_present", "New subscriptions can't have an id");

            var added = await db.Database.CreateExecutionStrategy().ExecuteAsync(async () =>
            {
                db.ChangeTracker.Clear();
                await using var tx = await db.Database.BeginTransactionAsync();
                // Lock this account through commit, including concurrent first subscriptions.
                await db.Database.ExecuteSqlInterpolatedAsync(
                    $"INSERT INTO Users (ExternalId) VALUES ({userId}) ON DUPLICATE KEY UPDATE Id = Id");
                var user = await GetOrCreate(userId);
                if (user.Subscriptions.Count >= limit)
                    return false;

                // A rolled-back SaveChanges may have assigned an ID and a now-detached owner.
                subscription.Id = 0;
                subscription.User = user;
                subscription.UserId = user.Id;
                user.Subscriptions.Add(subscription);
                await db.SaveChangesAsync();
                await tx.CommitAsync();
                return true;
            });
            if (!added)
                return Conflict();

            subEngine.AddNew(subscription);
            logger.LogInformation($"New subscription {subscription.TopicId} with filter {subscription.Filter} for user {userId} added");
            return subscription;
        }

        /// <summary>
        /// Remove a subscription
        /// </summary>
        /// <param name="userId"></param>
        /// <param name="subscription"></param>
        /// <returns></returns>
        [HttpDelete]
        [Route("{userId}/sub")]
        public async Task<Subscription> RemoveSubscription(string userId, [FromBody] Subscription subscription)
        {
            var user = await GetOrCreate(userId);
            Console.WriteLine(JsonConvert.SerializeObject(user));
            Console.WriteLine(JsonConvert.SerializeObject(subscription));
            var sub = user.Subscriptions.Where(s => s.UserId == user.Id && s.Id == subscription.Id ||
                (s.Price == subscription.Price || subscription.Price == default) 
                && s.Type == subscription.Type 
                && s.TopicId == subscription.TopicId
                && s.Filter == subscription.Filter
                && s.UserId == user.Id
            ).FirstOrDefault();
            Console.WriteLine("Removing sub " + sub?.Id);
            if (sub == null)
                return subscription;
            db.Subscriptions.Remove(sub);
            user.Subscriptions.Remove(sub);
            db.Update(user);
            await db.SaveChangesAsync();
            await subEngine.Unsubscribe(sub);

            return subscription;
        }

        /// <summary>
        /// Remove a subscription
        /// </summary>
        /// <param name="userId"></param>
        /// <returns></returns>
        [HttpDelete]
        [Route("{userId}/sub/all")]
        public async Task RemoveSubscriptions(string userId)
        {
            var user = await GetOrCreate(userId);
            user.Subscriptions.ForEach(sub =>
            {
                subEngine.Unsubscribe(sub);
            });
            db.Subscriptions.RemoveRange(user.Subscriptions);
            user.Subscriptions = new List<Subscription>();
            db.Update(user);
            await db.SaveChangesAsync();
        }
    }
}
