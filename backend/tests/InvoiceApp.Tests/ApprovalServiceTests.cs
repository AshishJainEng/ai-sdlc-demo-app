using System.Globalization;
using InvoiceApp.Domain;
using Moq;
using Xunit;

namespace InvoiceApp.Tests;

public class ApprovalServiceTests
{
    private static Invoice InvoiceWith(string id, InvoiceStatus status, decimal amount = 100m, List<string>? approvers = null) =>
        new()
        {
            Id = id,
            CustomerName = "Test School",
            Amount = amount,
            Status = status,
            Approvers = approvers ?? new List<string>()
        };

    [Fact]
    public void Submit_WhenInvoiceIsDraft_UpdatesRepositoryExactlyOnce()
    {
        var repository = new Mock<IInvoiceRepository>();
        var invoice = InvoiceWith("INV-1", InvoiceStatus.Draft, 100m);
        repository.Setup(r => r.GetById("INV-1")).Returns(invoice);

        var service = new ApprovalService(repository.Object);

        var result = service.Submit("INV-1");

        Assert.Equal("INV-1", result.Id);
        Assert.Equal(InvoiceStatus.PendingApproval, result.Status);
        Assert.Null(result.DecidedBy);
        Assert.Null(result.DecisionNote);
        repository.Verify(r => r.Update(It.Is<Invoice>(i =>
            i.Id == "INV-1" &&
            i.Status == InvoiceStatus.PendingApproval &&
            i.DecidedBy == null &&
            i.DecisionNote == null)), Times.Once);
    }

    [Fact]
    public void Submit_WhenInvoiceIsNotDraft_ThrowsExactMessageAndNeverUpdatesRepository()
    {
        var repository = new Mock<IInvoiceRepository>();
        var invoice = InvoiceWith("INV-1", InvoiceStatus.Approved, 100m);
        repository.Setup(r => r.GetById("INV-1")).Returns(invoice);

        var service = new ApprovalService(repository.Object);

        var exception = Assert.Throws<InvalidOperationException>(() => service.Submit("INV-1"));

        Assert.Equal("Invoice INV-1 is Approved; only drafts can be submitted.", exception.Message);
        repository.Verify(r => r.Update(It.IsAny<Invoice>()), Times.Never);
    }

    [Fact]
    public void Submit_WhenInvoiceDoesNotExist_ThrowsKeyNotFoundExceptionWithExactMessage()
    {
        var repository = new Mock<IInvoiceRepository>();
        repository.Setup(r => r.GetById("INV-404")).Returns((Invoice?)null);

        var service = new ApprovalService(repository.Object);

        var exception = Assert.Throws<KeyNotFoundException>(() => service.Submit("INV-404"));

        Assert.Equal("Invoice INV-404 was not found.", exception.Message);
        repository.Verify(r => r.Update(It.IsAny<Invoice>()), Times.Never);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(49_999)]
    [InlineData(50_000)]
    public void Approve_WhenAmountIsAtOrBelowManagerLimit_AllowsApprovalAndUpdatesExactlyOnce(decimal amount)
    {
        var repository = new Mock<IInvoiceRepository>();
        var invoice = InvoiceWith("INV-1", InvoiceStatus.PendingApproval, amount);
        repository.Setup(r => r.GetById("INV-1")).Returns(invoice);

        var service = new ApprovalService(repository.Object);

        var result = service.Approve("INV-1", "manager.one");

        Assert.Equal(InvoiceStatus.Approved, result.Status);
        Assert.Equal("manager.one", result.DecidedBy);
        Assert.NotNull(result.DecidedAt);
        Assert.Null(result.DecisionNote);
        Assert.Equal(new[] { "manager.one" }, result.Approvers);
        repository.Verify(r => r.Update(It.IsAny<Invoice>()), Times.Once);
    }

    [Theory]
    [InlineData(50_001, "Invoice amount £50,001.00 exceeds the Manager approval limit of £50,000.00. Only a Director may approve up to £500,000.00.")]
    [InlineData(499_999, "Invoice amount £499,999.00 exceeds the Manager approval limit of £50,000.00. Only a Director may approve up to £500,000.00.")]
    public void Approve_WhenAmountExceedsManagerLimitButIsNotDirector_RejectsWithExactMessageAndNeverUpdates(decimal amount, string expectedMessage)
    {
        var repository = new Mock<IInvoiceRepository>();
        var invoice = InvoiceWith("INV-1", InvoiceStatus.PendingApproval, amount);
        repository.Setup(r => r.GetById("INV-1")).Returns(invoice);

        var service = new ApprovalService(repository.Object);

        var result = service.Approve("INV-1", "manager.one");

        Assert.Equal(InvoiceStatus.PendingApproval, result.Status);
        Assert.Null(result.DecidedBy);
        Assert.Null(result.DecidedAt);
        Assert.Equal(expectedMessage, result.DecisionNote);
        Assert.Empty(result.Approvers);
        repository.Verify(r => r.Update(It.IsAny<Invoice>()), Times.Never);
    }

    [Theory]
    [InlineData(499_999)]
    [InlineData(500_000)]
    public void Approve_WhenAmountIsAtOrBelowDirectorLimitAndApproverIsDirector_ApprovesAndUpdatesExactlyOnce(decimal amount)
    {
        var repository = new Mock<IInvoiceRepository>();
        var invoice = InvoiceWith("INV-1", InvoiceStatus.PendingApproval, amount);
        repository.Setup(r => r.GetById("INV-1")).Returns(invoice);

        var service = new ApprovalService(repository.Object);

        var result = service.Approve("INV-1", "director.one");

        Assert.Equal(InvoiceStatus.Approved, result.Status);
        Assert.Equal("director.one", result.DecidedBy);
        Assert.NotNull(result.DecidedAt);
        Assert.Null(result.DecisionNote);
        Assert.Equal(new[] { "director.one" }, result.Approvers);
        repository.Verify(r => r.Update(It.IsAny<Invoice>()), Times.Once);
    }

    [Fact]
    public void ValidateApproval_WhenValueIsAtOrBelowManagerLimit_ReturnsNull()
    {
        var invoice = InvoiceWith("INV-1", InvoiceStatus.PendingApproval, 50_000m);
        var service = new ApprovalService(Mock.Of<IInvoiceRepository>());

        var result = service.ValidateApproval(invoice, "manager.one");

        Assert.Null(result);
    }

    [Theory]
    [InlineData(50_001)]
    [InlineData(499_999)]
    public void ValidateApproval_WhenManagerApprovesAboveManagerLimit_ReturnsExactManagerMessage(decimal amount)
    {
        var invoice = InvoiceWith("INV-1", InvoiceStatus.PendingApproval, amount);
        var service = new ApprovalService(Mock.Of<IInvoiceRepository>());

        var result = service.ValidateApproval(invoice, "manager.one");

        Assert.Equal(
            $"Invoice amount {amount.ToString("C", CultureInfo.GetCultureInfo("en-GB"))} exceeds the Manager approval limit of £50,000.00. Only a Director may approve up to £500,000.00.",
            result);
    }

    [Theory]
    [InlineData("manager.one", null)]
    [InlineData("director.one", "Invoice amount £500,001.00 exceeds the Director approval limit of £500,000.00. A single approver cannot approve amounts above that limit.")]
    public void ValidateApproval_WhenAmountExceedsDirectorLimit_UsesExactSingleApproverRules(string approver, string? expectedMessage)
    {
        var invoice = InvoiceWith("INV-1", InvoiceStatus.PendingApproval, 500_001m, null);
        var service = new ApprovalService(Mock.Of<IInvoiceRepository>());

        var result = service.ValidateApproval(invoice, approver);

        Assert.Equal(expectedMessage, result);
    }

    [Fact]
    public void ValidateApproval_WhenSecondApproverIsManagerAboveDirectorLimit_ReturnsExactMessage()
    {
        var invoice = InvoiceWith("INV-1", InvoiceStatus.PendingApproval, 500_001m, new List<string> { "manager.one" });
        var service = new ApprovalService(Mock.Of<IInvoiceRepository>());

        var result = service.ValidateApproval(invoice, "manager.two");

        Assert.Equal(
            "Invoice amount £500,001.00 requires two distinct approvers, and the second approver must be a Director.",
            result);
    }

    [Fact]
    public void ValidateApproval_WhenSecondApproverIsDirectorAboveDirectorLimit_ReturnsNull()
    {
        var invoice = InvoiceWith("INV-1", InvoiceStatus.PendingApproval, 500_001m, new List<string> { "manager.one" });
        var service = new ApprovalService(Mock.Of<IInvoiceRepository>());

        var result = service.ValidateApproval(invoice, "director.two");

        Assert.Null(result);
    }

    [Fact]
    public void ValidateApproval_WhenApproverAlreadyExistsCaseInsensitive_ReturnsExactDuplicateMessage()
    {
        var invoice = InvoiceWith(
            "INV-1",
            InvoiceStatus.PendingApproval,
            500_001m,
            new List<string> { "Manager.One", "Director.Two" });
        var service = new ApprovalService(Mock.Of<IInvoiceRepository>());

        var result = service.ValidateApproval(invoice, "director.two");

        Assert.Equal("A user cannot approve the same invoice twice.", result);
    }

    [Fact]
    public void Approve_WhenAmountExceedsDirectorLimitAndFirstApproverIsDirector_RejectsWithExactMessageAndNeverUpdates()
    {
        var repository = new Mock<IInvoiceRepository>();
        var invoice = InvoiceWith("INV-1", InvoiceStatus.PendingApproval, 500_001m, null);
        repository.Setup(r => r.GetById("INV-1")).Returns(invoice);

        var service = new ApprovalService(repository.Object);

        var result = service.Approve("INV-1", "director.one");

        Assert.Equal(InvoiceStatus.PendingApproval, result.Status);
        Assert.Null(result.DecidedBy);
        Assert.Null(result.DecidedAt);
        Assert.Equal(
            "Invoice amount £500,001.00 exceeds the Director approval limit of £500,000.00. A single approver cannot approve amounts above that limit.",
            result.DecisionNote);
        Assert.Empty(result.Approvers);
        repository.Verify(r => r.Update(It.IsAny<Invoice>()), Times.Never);
    }

    [Fact]
    public void Approve_WhenAmountExceedsDirectorLimitAndFirstApproverIsManager_LeavesInvoicePendingAndUpdatesOnce()
    {
        var repository = new Mock<IInvoiceRepository>();
        var invoice = InvoiceWith("INV-1", InvoiceStatus.PendingApproval, 500_001m, null);
        repository.Setup(r => r.GetById("INV-1")).Returns(invoice);

        var service = new ApprovalService(repository.Object);

        var result = service.Approve("INV-1", "manager.one");

        Assert.Equal(InvoiceStatus.PendingApproval, result.Status);
        Assert.Null(result.DecidedBy);
        Assert.Null(result.DecidedAt);
        Assert.Null(result.DecisionNote);
        Assert.Equal(new[] { "manager.one" }, result.Approvers);
        repository.Verify(r => r.Update(It.Is<Invoice>(i =>
            i.Id == "INV-1" &&
            i.Status == InvoiceStatus.PendingApproval &&
            i.DecidedBy == null &&
            i.DecisionNote == null &&
            i.Approvers.Count == 1 &&
            i.Approvers[0] == "manager.one")), Times.Once);
    }

    [Fact]
    public void Approve_WhenAmountExceedsDirectorLimitAndSecondApproverIsDirector_ApprovesAndUpdatesExactlyOnce()
    {
        var repository = new Mock<IInvoiceRepository>();
        var invoice = InvoiceWith("INV-1", InvoiceStatus.PendingApproval, 500_001m, new List<string> { "manager.one" });
        repository.Setup(r => r.GetById("INV-1")).Returns(invoice);

        var service = new ApprovalService(repository.Object);

        var result = service.Approve("INV-1", "director.two");

        Assert.Equal(InvoiceStatus.Approved, result.Status);
        Assert.Equal("director.two", result.DecidedBy);
        Assert.NotNull(result.DecidedAt);
        Assert.Null(result.DecisionNote);
        Assert.Equal(new[] { "manager.one", "director.two" }, result.Approvers);
        repository.Verify(r => r.Update(It.IsAny<Invoice>()), Times.Once);
    }

    [Fact]
    public void Approve_WhenAmountExceedsDirectorLimitAndSecondApproverIsNotDirector_RejectsWithExactMessageAndNeverUpdates()
    {
        var repository = new Mock<IInvoiceRepository>();
        var invoice = InvoiceWith("INV-1", InvoiceStatus.PendingApproval, 500_001m, new List<string> { "manager.one" });
        repository.Setup(r => r.GetById("INV-1")).Returns(invoice);

        var service = new ApprovalService(repository.Object);

        var result = service.Approve("INV-1", "manager.two");

        Assert.Equal(InvoiceStatus.PendingApproval, result.Status);
        Assert.Null(result.DecidedBy);
        Assert.Null(result.DecidedAt);
        Assert.Equal(
            "Invoice amount £500,001.00 requires two distinct approvers, and the second approver must be a Director.",
            result.DecisionNote);
        Assert.Equal(new[] { "manager.one" }, result.Approvers);
        repository.Verify(r => r.Update(It.IsAny<Invoice>()), Times.Never);
    }

    [Fact]
    public void Approve_WhenDuplicateApproverExistsCaseInsensitive_RejectsAndNeverUpdatesRepository()
    {
        var repository = new Mock<IInvoiceRepository>();
        var invoice = InvoiceWith(
            "INV-1",
            InvoiceStatus.PendingApproval,
            500_001m,
            new List<string> { "manager.one", "director.two" });
        repository.Setup(r => r.GetById("INV-1")).Returns(invoice);

        var service = new ApprovalService(repository.Object);

        var result = service.Approve("INV-1", "DIRECTOR.TWO");

        Assert.Equal(InvoiceStatus.PendingApproval, result.Status);
        Assert.Null(result.DecidedBy);
        Assert.Null(result.DecidedAt);
        Assert.Equal("A user cannot approve the same invoice twice.", result.DecisionNote);
        Assert.Equal(new[] { "manager.one", "director.two" }, result.Approvers);
        repository.Verify(r => r.Update(It.IsAny<Invoice>()), Times.Never);
    }

    [Fact]
    public void Reject_WhenReasonIsProvided_UpdatesRepositoryExactlyOnce()
    {
        var repository = new Mock<IInvoiceRepository>();
        var invoice = InvoiceWith("INV-1", InvoiceStatus.PendingApproval, 100m);
        repository.Setup(r => r.GetById("INV-1")).Returns(invoice);

        var service = new ApprovalService(repository.Object);

        var result = service.Reject("INV-1", "demo.approver", "Duplicate invoice");

        Assert.Equal(InvoiceStatus.Rejected, result.Status);
        Assert.Equal("demo.approver", result.DecidedBy);
        Assert.NotNull(result.DecidedAt);
        Assert.Equal("Duplicate invoice", result.DecisionNote);
        repository.Verify(r => r.Update(It.Is<Invoice>(i =>
            i.Id == "INV-1" &&
            i.Status == InvoiceStatus.Rejected &&
            i.DecidedBy == "demo.approver" &&
            i.DecisionNote == "Duplicate invoice")), Times.Once);
    }

    [Fact]
    public void Reject_WhenReasonIsBlank_ThrowsExactArgumentExceptionAndNeverUpdates()
    {
        var repository = new Mock<IInvoiceRepository>();
        var invoice = InvoiceWith("INV-1", InvoiceStatus.PendingApproval, 100m);
        repository.Setup(r => r.GetById("INV-1")).Returns(invoice);

        var service = new ApprovalService(repository.Object);

        var exception = Assert.Throws<ArgumentException>(() => service.Reject("INV-1", "demo.approver", "   "));

        Assert.Equal("A reason is required to reject an invoice. (Parameter 'reason')", exception.Message);
        repository.Verify(r => r.Update(It.IsAny<Invoice>()), Times.Never);
    }

    [Fact]
    public void Reject_WhenInvoiceIsNotPending_ThrowsExactMessageAndNeverUpdates()
    {
        var repository = new Mock<IInvoiceRepository>();
        var invoice = InvoiceWith("INV-1", InvoiceStatus.Approved, 100m);
        repository.Setup(r => r.GetById("INV-1")).Returns(invoice);

        var service = new ApprovalService(repository.Object);

        var exception = Assert.Throws<InvalidOperationException>(() => service.Reject("INV-1", "demo.approver", "Duplicate invoice"));

        Assert.Equal("Invoice INV-1 is Approved; only pending invoices can be decided.", exception.Message);
        repository.Verify(r => r.Update(It.IsAny<Invoice>()), Times.Never);
    }

    [Fact]
    public void ValidateApproval_WhenApproversListIsNull_UsesEmptyCollectionAndDoesNotRejectDirector()
    {
        var invoice = InvoiceWith("INV-1", InvoiceStatus.PendingApproval, 500_001m);
        invoice.Approvers = null!;
        var service = new ApprovalService(Mock.Of<IInvoiceRepository>());

        var result = service.ValidateApproval(invoice, "director.one");

        Assert.Equal(
            "Invoice amount £500,001.00 exceeds the Director approval limit of £500,000.00. A single approver cannot approve amounts above that limit.",
            result);
    }

    [Fact]
    public void Invoice_DefaultValues_AreEmptyStringsAndEmptyApproverList()
    {
        var invoice = new Invoice();

        Assert.Equal(string.Empty, invoice.Id);
        Assert.Equal(string.Empty, invoice.CustomerName);
        Assert.Equal(0m, invoice.Amount);
        Assert.Equal(InvoiceStatus.Draft, invoice.Status);
        Assert.Null(invoice.DecidedBy);
        Assert.Null(invoice.DecidedAt);
        Assert.Null(invoice.DecisionNote);
        Assert.Empty(invoice.Approvers);
    }
}
