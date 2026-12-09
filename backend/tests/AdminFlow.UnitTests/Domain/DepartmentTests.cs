using AdminFlow.Domain.Departments;

namespace AdminFlow.UnitTests.Domain;

public class DepartmentTests
{
    [Fact]
    public void Create_WithValidData_NormalizesNameAndCode()
    {
        var department = Department.Create("  Human Resources ", " hr ");

        Assert.Equal("Human Resources", department.Name);
        Assert.Equal("HR", department.Code);
        Assert.True(department.IsActive);
        Assert.NotEqual(Guid.Empty, department.Id);
    }

    [Theory]
    [InlineData("", "HR")]
    [InlineData("   ", "HR")]
    [InlineData("Human Resources", "")]
    [InlineData("Human Resources", "  ")]
    public void Create_WithMissingNameOrCode_Throws(string name, string code)
    {
        Assert.Throws<ArgumentException>(() => Department.Create(name, code));
    }

    [Fact]
    public void Deactivate_SetsIsActiveFalse_AndTouchesUpdatedAt()
    {
        var department = Department.Create("Finance", "FIN");

        department.Deactivate();

        Assert.False(department.IsActive);
        Assert.NotNull(department.UpdatedAtUtc);
    }
}
