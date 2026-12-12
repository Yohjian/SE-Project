using Microsoft.EntityFrameworkCore;
using QuattroLingo.Entities;

namespace QuattroLingo.Tests.Data
{
    public class AppDbContextModelTests
    {
        [Fact]
        public void SetFolderSets_EverySetNeedsAFolderAndIsDeletedWithIt()
        {
            using var db = TestDb.Create();

            var foreignKey = db.Model.FindEntityType(typeof(VocabularySet))!
                .GetForeignKeys()
                .Single(fk => fk.PrincipalEntityType.ClrType == typeof(SetFolder));

            Assert.Equal(DeleteBehavior.Cascade, foreignKey.DeleteBehavior);
            Assert.True(foreignKey.IsRequired);
            Assert.Equal(nameof(VocabularySet.FolderId), foreignKey.Properties.Single().Name);
        }
    }
}
