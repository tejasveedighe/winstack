using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace WinStack.Data.Migrations;

[DbContext(typeof(AppDbContext))]
internal sealed class AppDbContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder) => BuildRegularWinColorModel(modelBuilder);

    internal static void BuildRegularWinColorModel(ModelBuilder modelBuilder)
    {
        BuildWinColorModel(modelBuilder);
        modelBuilder.Entity("WinStack.Models.RegularWin").Property<string>("Color").HasColumnType("TEXT");
    }

    internal static void BuildWinColorModel(ModelBuilder modelBuilder)
    {
        BuildRegularWinsModel(modelBuilder);
        modelBuilder.Entity("WinStack.Models.Win").Property<string>("Color").HasColumnType("TEXT");
    }

    internal static void BuildRegularWinsModel(ModelBuilder modelBuilder)
    {
        BuildInitialModel(modelBuilder);

        modelBuilder.Entity("WinStack.Models.RegularWin", win =>
        {
            win.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("TEXT");
            win.Property<string>("Description").IsRequired().HasMaxLength(500).HasColumnType("TEXT");
            win.HasKey("Id");
            win.ToTable("RegularWins");
        });
    }

    internal static void BuildInitialModel(ModelBuilder modelBuilder)
    {
        modelBuilder.HasAnnotation("ProductVersion", "10.0.14");

        modelBuilder.Entity("WinStack.Models.Win", win =>
        {
            win.Property<Guid>("Id").ValueGeneratedOnAdd().HasColumnType("TEXT");
            win.Property<string>("Description").IsRequired().HasMaxLength(500).HasColumnType("TEXT");
            win.Property<DateTime>("CreatedAt").HasColumnType("TEXT");
            win.Property<DateTime?>("UpdatedAt").HasColumnType("TEXT");
            win.HasKey("Id");
            win.HasIndex("CreatedAt", "Id").IsDescending(true, true);
            win.ToTable("Wins");
        });
    }
}
