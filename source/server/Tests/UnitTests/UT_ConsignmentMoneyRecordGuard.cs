using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.CompilerServices;
using DOL.Database;
using DOL.GS.ServerRules;
using NUnit.Framework;

namespace DOL.GS.Tests
{
    /// <summary>
    /// A consignment merchant whose DbHouseConsignmentMerchant row is missing must not throw when money is added,
    /// and must not invent money. Real players only (bots don't use consignment merchants).
    /// </summary>
    [TestFixture, NonParallelizable]
    public sealed class UT_ConsignmentMoneyRecordGuard
    {
        private GameServer _previousServer;

        private sealed class InertServer : GameServer
        {
            public static IObjectDatabase Store;
            protected override IServerRules ServerRulesImpl => new NormalServerRules();
            protected override IObjectDatabase DataBaseImpl => Store;
        }

        /// <summary>Finds only <see cref="Row"/>; without one, every select is empty.</summary>
        public class OneRowDatabase : DispatchProxy
        {
            public DbHouseConsignmentMerchant Row;

            protected override object Invoke(MethodInfo method, object[] args)
            {
                if (method.ReturnType == typeof(bool))
                    return true;
                if (method.ReturnType == typeof(DbHouseConsignmentMerchant))
                    return Row;
                if (method.ReturnType.IsGenericType && typeof(IEnumerable).IsAssignableFrom(method.ReturnType))
                {
                    Type element = method.ReturnType.GetGenericArguments()[0];
                    IList list = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(element));
                    if (element == typeof(DbHouseConsignmentMerchant) && Row != null)
                        list.Add(Row);
                    return list;
                }
                return null;
            }
        }

        [SetUp]
        public void SetUp() => _previousServer = GameServer.Instance;

        [TearDown]
        public void TearDown()
        {
            GameServer.LoadTestDouble(_previousServer);
            InertServer.Store = null;
        }

        [Test]
        public void WithoutMoneyRow_DoesNotThrowOrInventMoney()
        {
            UseDatabase(null);
            ConsignmentState state = new("missing-row-owner");

            Assert.DoesNotThrow(() => state.AddMoney(1_000));
            Assert.DoesNotThrow(() => state.SetTotalMoney(1_000));
            Assert.That(state.GetTotalMoney(), Is.Zero);
        }

        [Test]
        public void WithMoneyRow_SavesTheNewAmount()
        {
            DbHouseConsignmentMerchant row = new() { HouseNumber = 7, Money = 5_000 };
            UseDatabase(row);
            ConsignmentState state = new("row-owner");

            state.AddMoney(1_000);

            Assert.That(state.GetTotalMoney(), Is.EqualTo(6_000));
            Assert.That(row.Money, Is.EqualTo(6_000));
        }

        private static void UseDatabase(DbHouseConsignmentMerchant row)
        {
            IObjectDatabase database = DispatchProxy.Create<IObjectDatabase, OneRowDatabase>();
            ((OneRowDatabase)(object)database).Row = row;
            InertServer.Store = database;
            GameServer.LoadTestDouble((InertServer)RuntimeHelpers.GetUninitializedObject(typeof(InertServer)));
        }
    }
}
