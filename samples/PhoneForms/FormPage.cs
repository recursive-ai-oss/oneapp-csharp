using OneUI.Components;

namespace PhoneFormsSample;

/// <summary>Every value a control gives back lands in a state property, and the page prints them so a run can be read without a screen.</summary>
public partial class FormPage
{
    [State] public partial string Name { get; set; }
    [State] public partial string Email { get; set; }
    [State] public partial string Age { get; set; }
    [State] public partial string Birthday { get; set; }
    [State] public partial string Alarm { get; set; }
    [State] public partial string Plan { get; set; }
    [State] public partial string Accent { get; set; }
    [State] public partial string Photo { get; set; }

    /// <summary>Creates the form with its starting values.</summary>
    public FormPage()
    {
        Name = "";
        Email = "";
        Age = "";
        Birthday = "";
        Alarm = "";
        Plan = "free";
        Accent = "#336699";
        Photo = "";
    }

    private string Summary => $"name={Name} email={Email} age={Age} birthday={Birthday} alarm={Alarm} plan={Plan} accent={Accent} photo={Photo}";

    private void Report()
    {
        Console.WriteLine("phoneforms: " + Summary);
    }

    private void PhotoChanged(DomEvent e) => Report();
}
