using AdminFlow.Domain.Common;

namespace AdminFlow.Domain.Departments;

public class Department : Entity
{
    public string Name { get; private set; } = string.Empty;
    public string Code { get; private set; } = string.Empty;
    public bool IsActive { get; private set; } = true;

    private Department() { }

    public static Department Create(string name, string code)
    {
        var department = new Department();
        department.SetDetails(name, code);
        return department;
    }

    public void Update(string name, string code)
    {
        SetDetails(name, code);
        Touch();
    }

    public void Deactivate()
    {
        IsActive = false;
        Touch();
    }

    public void Activate()
    {
        IsActive = true;
        Touch();
    }

    private void SetDetails(string name, string code)
    {
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("Department name is required.", nameof(name));
        if (string.IsNullOrWhiteSpace(code))
            throw new ArgumentException("Department code is required.", nameof(code));

        Name = name.Trim();
        Code = code.Trim().ToUpperInvariant();
    }
}
