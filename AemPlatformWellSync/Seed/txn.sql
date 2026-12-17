-- Example table written by PersistorService. Replace with your own.
CREATE TABLE IF NOT EXISTS txn (
    transaction_id          varchar(50)     NOT NULL PRIMARY KEY,
    transaction_amount      numeric(12, 2)  NOT NULL,
    transaction_timestamp   timestamptz     NOT NULL,
    response_code           varchar(20)     NOT NULL,
    response_desc           text,
    txn_json                jsonb           NOT NULL,
    created_at              timestamptz     NOT NULL DEFAULT now(),
    updated_at              timestamptz     NOT NULL DEFAULT now()
);
