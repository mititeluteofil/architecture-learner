package dev.architecturelearner.loanservicing.payments.application.port.in;

/** The refund worker's job: sends pending refunds back through the refund gateway. */
public interface IssueRefunds {

    /** Returns how many refunds were issued. */
    int issuePending();
}
