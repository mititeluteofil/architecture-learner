package dev.architecturelearner.loanservicing.loan.application.testing;

import java.time.Clock;
import java.time.Instant;
import java.time.LocalDate;
import java.time.ZoneId;
import java.time.ZoneOffset;

/** A clock that always reads midnight UTC of one date. */
public final class FixedClock {

    private FixedClock() {
    }

    public static Clock at(LocalDate date) {
        Instant instant = date.atStartOfDay(ZoneOffset.UTC).toInstant();
        return Clock.fixed(instant, ZoneId.of("UTC"));
    }
}
