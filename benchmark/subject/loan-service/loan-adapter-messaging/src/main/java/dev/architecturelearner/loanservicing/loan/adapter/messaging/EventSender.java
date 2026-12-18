package dev.architecturelearner.loanservicing.loan.adapter.messaging;

/** Sends one record and returns only once the broker has acknowledged it. */
public interface EventSender {

    void send(String topic, String key, String value) throws Exception;
}
