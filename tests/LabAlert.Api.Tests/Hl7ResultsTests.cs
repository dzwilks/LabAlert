using LabAlert;

namespace LabAlert.Api.Tests;

[TestFixture]
public class Hl7ResultsTests
{
    private static string BuildOruMessage(params string[] segments) =>
        string.Join("\r", segments) + "\r";

    [Test]
    public void Parse_ValidOruR01_MapsAllFieldsCorrectly()
    {
        var message = BuildOruMessage(
            @"MSH|^~\&|LAB|FAC|EMR|HOSP|20261129120000||ORU^R01|MSG001|P|2.5",
            "PID|1||P12345^^^MRN||Doe^Jane^A||19800101|F",
            "PV1|1|I|ICU^101^A",
            "OBR|1|PLACER1|FILLER1|CBC^Complete Blood Count",
            "OBX|1|NM|WBC^White Blood Cell||14.5|10*3/uL|4.5-11.0|H|||F");

        var results = Hl7Results.Parse(message);

        Assert.That(results, Has.Count.EqualTo(1));
        Assert.That(results[0], Is.EqualTo(new LabResult(
            PatientId: "P12345",
            PatientName: "Jane Doe",
            Unit: "ICU",
            OrderId: "FILLER1",
            OrderName: "Complete Blood Count",
            TestCode: "WBC",
            TestName: "White Blood Cell",
            Value: "14.5",
            Units: "10*3/uL",
            ReferenceRange: "4.5-11.0",
            AbnormalFlag: "H",
            Severity: "Abnormal")));
    }

    [Test]
    public void Parse_FallbacksAndCompositeValues_PreservesExpectedValues()
    {
        var message = BuildOruMessage(
            @"MSH|^~\&|LAB|FAC|EMR|HOSP|20261129120000||ORU^R01|MSG002|P|2.5",
            "PID|1||P999||Smith",
            "OBR|1|PLACER99||BMP",
            "OBX|1|TX|NOTE^Lab Note||Line1^Sub~Line2|text||N~A|||F");

        var results = Hl7Results.Parse(message);

        Assert.That(results, Has.Count.EqualTo(1));
        Assert.Multiple(() =>
        {
            Assert.That(results[0].PatientName, Is.EqualTo("Smith"));
            Assert.That(results[0].Unit, Is.EqualTo(""));
            Assert.That(results[0].OrderId, Is.EqualTo("PLACER99"));
            Assert.That(results[0].OrderName, Is.EqualTo("BMP"));
            Assert.That(results[0].Value, Is.EqualTo("Line1^Sub~Line2"));
            Assert.That(results[0].AbnormalFlag, Is.EqualTo("N~A"));
            Assert.That(results[0].Severity, Is.EqualTo("Abnormal"));
        });
    }

    [Test]
    public void Parse_MultiplePatientsAndOrders_ResetsPatientUnitAndOrderContext()
    {
        var message = BuildOruMessage(
            @"MSH|^~\&|LAB|FAC|EMR|HOSP|20261129120000||ORU^R01|MSG003|P|2.5",
            "PID|1||P1||Alpha^Alice",
            "PV1|1|I|WARD_A",
            "OBR|1||ORD1|CHEM^Chemistry",
            "OBX|1|NM|K^Potassium||6.8|mmol/L|3.5-5.0|HH|||F",
            "OBR|2||ORD2|HEME^Hematology",
            "OBX|1|NM|HGB^Hemoglobin||13.2|g/dL|12.0-16.0|N|||F",
            "PID|2||P2||Beta^Bob",
            "OBR|1||ORD3|UA^Urinalysis",
            "OBX|1|NM|GLU^Glucose||75|mg/dL|70-100||||F");

        var results = Hl7Results.Parse(message);

        Assert.That(results, Has.Count.EqualTo(3));
        Assert.Multiple(() =>
        {
            Assert.That(results[0].PatientId, Is.EqualTo("P1"));
            Assert.That(results[0].Unit, Is.EqualTo("WARD_A"));
            Assert.That(results[0].OrderId, Is.EqualTo("ORD1"));
            Assert.That(results[0].Severity, Is.EqualTo("Critical"));

            Assert.That(results[1].PatientId, Is.EqualTo("P1"));
            Assert.That(results[1].Unit, Is.EqualTo("WARD_A"));
            Assert.That(results[1].OrderId, Is.EqualTo("ORD2"));
            Assert.That(results[1].Severity, Is.EqualTo("Normal"));

            Assert.That(results[2].PatientId, Is.EqualTo("P2"));
            Assert.That(results[2].PatientName, Is.EqualTo("Bob Beta"));
            Assert.That(results[2].Unit, Is.EqualTo(""));
            Assert.That(results[2].OrderId, Is.EqualTo("ORD3"));
            Assert.That(results[2].Severity, Is.EqualTo("Normal"));
        });
    }

    [TestCase("AA", "10", "5-15", "Critical")]
    [TestCase("hh", "10", "5-15", "Critical")]
    [TestCase("LL", "10", "5-15", "Critical")]
    [TestCase("panic", "10", "5-15", "Critical")]
    [TestCase("N~HH", "10", "5-15", "Critical")]
    [TestCase("H", "10", "5-15", "Abnormal")]
    [TestCase("L", "10", "5-15", "Abnormal")]
    [TestCase("A", "10", "5-15", "Abnormal")]
    [TestCase("N", "5", "5-15", "Normal")]
    [TestCase("n", "15", "5-15", "Normal")]
    [TestCase("", "10", "5-15", "Normal")]
    [TestCase("N", "4.9", "5-15", "Abnormal")]
    [TestCase("", "15.1", "5-15", "Abnormal")]
    [TestCase("", "-11", "-10--2", "Abnormal")]
    [TestCase("", "-5", "-10--2", "Normal")]
    [TestCase("", ".5", ".5-1.5", "Normal")]
    [TestCase("", "Positive", "Negative", "Normal")]
    [TestCase("N", "10", "<15", "Normal")]
    [TestCase("N", "10", "15-5", "Normal")]
    public void Parse_SeverityRules_ClassifiesExpectedSeverity(
        string flag,
        string value,
        string range,
        string expectedSeverity)
    {
        var message = BuildOruMessage(
            @"MSH|^~\&|LAB|FAC|EMR|HOSP|20261129120000||ORU^R01|MSG_SEV|P|2.5",
            "PID|1||P1||Doe^Jane",
            "OBR|1||ORD1|PANEL",
            $"OBX|1|NM|TEST^Test||{value}|u|{range}|{flag}|||F");

        var results = Hl7Results.Parse(message);

        Assert.That(results[0].Severity, Is.EqualTo(expectedSeverity));
    }

    [Test]
    public void Parse_NonOruR01Message_ThrowsInvalidDataException()
    {
        var message = BuildOruMessage(
            @"MSH|^~\&|ADT|FAC|EMR|HOSP|20261129120000||ADT^A01|MSG004|P|2.5",
            "PID|1||P1||Doe^Jane");

        Assert.Throws<InvalidDataException>(() => Hl7Results.Parse(message));
    }

    [Test]
    public void Parse_MissingMessageControlId_ThrowsInvalidDataException()
    {
        var message = BuildOruMessage(
            @"MSH|^~\&|LAB|FAC|EMR|HOSP|20261129120000||ORU^R01||P|2.5",
            "PID|1||P1||Doe^Jane",
            "OBR|1||ORD1|PANEL",
            "OBX|1|NM|TEST||5|u|1-10|N|||F");

        Assert.Throws<InvalidDataException>(() => Hl7Results.Parse(message));
    }

    [Test]
    public void Parse_MissingPatientId_ThrowsInvalidDataException()
    {
        var message = BuildOruMessage(
            @"MSH|^~\&|LAB|FAC|EMR|HOSP|20261129120000||ORU^R01|MSG005|P|2.5",
            "PID|1||||Doe^Jane",
            "OBR|1||ORD1|PANEL",
            "OBX|1|NM|TEST||5|u|1-10|N|||F");

        Assert.Throws<InvalidDataException>(() => Hl7Results.Parse(message));
    }

    [Test]
    public void Parse_ObxWithoutOrder_ThrowsInvalidDataException()
    {
        var message = BuildOruMessage(
            @"MSH|^~\&|LAB|FAC|EMR|HOSP|20261129120000||ORU^R01|MSG006|P|2.5",
            "PID|1||P1||Doe^Jane",
            "OBX|1|NM|TEST||5|u|1-10|N|||F");

        Assert.Throws<InvalidDataException>(() => Hl7Results.Parse(message));
    }

    [Test]
    public void Parse_NoObxSegments_ThrowsInvalidDataException()
    {
        var message = BuildOruMessage(
            @"MSH|^~\&|LAB|FAC|EMR|HOSP|20261129120000||ORU^R01|MSG007|P|2.5",
            "PID|1||P1||Doe^Jane",
            "OBR|1||ORD1|PANEL");

        Assert.Throws<InvalidDataException>(() => Hl7Results.Parse(message));
    }
}
