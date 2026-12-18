package dev.architecturelearner.loanservicing.payments.application.port.in;

/** Makes the refunds that are due, each in its own transaction, and feeds the outcome to the saga. */
public interface ProcessRefunds {

    /** Returns how many refunds were attempted. */
    int process();
}
