package config

import "os"

type Config struct {
	KafkaBrokers string
}

func Load() Config {
	brokers := os.Getenv("KAFKA_BROKERS")
	if brokers == "" {
		brokers = "localhost:29092"
	}

	return Config{
		KafkaBrokers: brokers,
	}
}
