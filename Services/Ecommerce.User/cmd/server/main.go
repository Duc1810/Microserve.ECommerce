package main

import (
	"fmt"
	"log"
	"os"

	"ecommerce.user/config"
	"ecommerce.user/internal/domain"
	"ecommerce.user/internal/handler"
	"ecommerce.user/internal/repository"
	"ecommerce.user/internal/usecase"
	"github.com/gin-gonic/gin"
	"github.com/segmentio/kafka-go"
	"github.com/sirupsen/logrus"
	"gorm.io/driver/postgres"
	"gorm.io/gorm"
)

func pingKafka(broker string) {
	fmt.Println("Pinging Kafka at", broker)

	conn, err := kafka.Dial("tcp", broker)
	if err != nil {
		log.Printf("kafka ping failed: %v", err)
		return
	}
	defer conn.Close()

	brokers, err := conn.Brokers()
	if err != nil {
		log.Printf("failed to read broker metadata: %v", err)
		return
	}

	fmt.Println("Kafka OK, brokers:")
	for _, b := range brokers {
		fmt.Printf("  id=%d host=%s port=%d\n", b.ID, b.Host, b.Port)
	}
}

func main() {
	cfg := config.Load()

	go pingKafka(cfg.KafkaBrokers)

	dsn := os.Getenv("DATABASE_DSN")
	jwtSecret := os.Getenv("JWT_SECRET")
	if dsn == "" || jwtSecret == "" {
		log.Fatal("DATABASE_DSN and JWT_SECRET are required")
	}
	db, err := gorm.Open(postgres.Open(dsn), &gorm.Config{})
	if err != nil {
		log.Fatalf("failed to connect database: %v", err)
	}

	if err := db.AutoMigrate(&domain.User{}); err != nil {
		log.Fatalf("migration failed: %v", err)
	}
	fmt.Println("Migration done")

	logger := logrus.New()

	repo := repository.NewUserRepository(db)
	uc := usecase.NewUserUseCase(repo, logger, jwtSecret)
	userHandler := handler.NewUserHandler(uc, logger, jwtSecret)

	r := gin.Default()
	userHandler.RegisterRoutes(r)

	fmt.Println("UserService listening on :8090")
	if err := r.Run(":8090"); err != nil {
		log.Fatalf("server failed: %v", err)
	}
}
