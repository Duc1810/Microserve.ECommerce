-- Applied inside a transaction before the consumer starts.
SELECT pg_advisory_xact_lock(421878991);
CREATE SEQUENCE IF NOT EXISTS payment_order_code START 1000000000000 MAXVALUE 9007199254740991;
CREATE TABLE IF NOT EXISTS payment_attempts (
    order_id uuid PRIMARY KEY,
    order_code bigint NOT NULL UNIQUE DEFAULT nextval('payment_order_code'),
    amount numeric NOT NULL,
    currency text NOT NULL DEFAULT 'VND' CHECK (currency = 'VND'),
    created_at timestamptz NOT NULL DEFAULT now(),
    updated_at timestamptz NOT NULL DEFAULT now(),
    state text NOT NULL DEFAULT 'pending'
        CHECK (state IN ('pending','unknown','created','failed')),
    checkout_url text,
    failure_reason text,
    message_id uuid NOT NULL,
    published boolean NOT NULL DEFAULT false,
    lease_id uuid,
    available_at timestamptz NOT NULL DEFAULT now()
);
CREATE INDEX IF NOT EXISTS ix_payment_attempts_ready ON payment_attempts(available_at)
WHERE NOT published;
