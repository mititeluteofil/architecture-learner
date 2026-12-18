package dev.architecturelearner.loanservicing.payments.application.port.in;

/** Issues the refunds the sagas asked for through the refund gateway; a failed one stays for the next run. */
public interface IssueRequestedRefunds {

    /** Returns how many refunds were issued. */
    int issue();
}
