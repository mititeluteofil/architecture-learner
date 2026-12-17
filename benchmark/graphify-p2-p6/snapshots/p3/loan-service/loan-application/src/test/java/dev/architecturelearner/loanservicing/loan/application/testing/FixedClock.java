package dev.architecturelearner.loanservicing.loan.application.testing;

import java.time.Clock;
import java.time.Instant;
import java.time.LocalDate;
import java.time.ZoneId;
import java.time.ZoneOffset;

/** A clock whose date can be moved by tests. */
public final class FixedClock extends Clock {

    private Instant now;

    public FixedClock(LocalDate today) {
        this.now = today.atStartOfDay(ZoneOffset.UTC).toInstant();
    }

    public void setToday(LocalDate today) {
        this.now = today.atStartOfDay(ZoneOffset.UTC).toInstant();
    }

    @Override
    public ZoneId getZone() {
        return ZoneOffset.UTC;
    }

    @Override
    public Clock withZone(ZoneId zone) {
        return this;
    }

    @Override
    public Instant instant() {
        return now;
    }
}
