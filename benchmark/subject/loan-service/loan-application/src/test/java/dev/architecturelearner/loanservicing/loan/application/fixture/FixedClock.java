package dev.architecturelearner.loanservicing.loan.application.fixture;

import java.time.Clock;
import java.time.Instant;
import java.time.LocalDate;
import java.time.ZoneOffset;

/** Settable UTC clock for tests. */
public final class FixedClock extends Clock {

    private Instant now;

    public FixedClock(LocalDate day) {
        this.now = day.atStartOfDay(ZoneOffset.UTC).toInstant();
    }

    public void setDay(LocalDate day) {
        this.now = day.atStartOfDay(ZoneOffset.UTC).toInstant();
    }

    @Override
    public ZoneOffset getZone() {
        return ZoneOffset.UTC;
    }

    @Override
    public Clock withZone(java.time.ZoneId zone) {
        return Clock.fixed(now, zone);
    }

    @Override
    public Instant instant() {
        return now;
    }
}
