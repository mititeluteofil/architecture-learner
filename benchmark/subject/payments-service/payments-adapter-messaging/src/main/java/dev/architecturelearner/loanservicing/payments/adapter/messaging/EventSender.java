package dev.architecturelearner.loanservicing.payments.adapter.messaging;

/** Sends one record and returns only once the broker has acknowledged it. */
public interface EventSender {

    void send(String topic, String key, String value) throws Exception;
}
