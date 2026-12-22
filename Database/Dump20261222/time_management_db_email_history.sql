-- MySQL dump 10.13  Distrib 8.0.46, for Win64 (x86_64)
--
-- Host: localhost    Database: time_management_db
-- ------------------------------------------------------
-- Server version	8.0.46

/*!40101 SET @OLD_CHARACTER_SET_CLIENT=@@CHARACTER_SET_CLIENT */;
/*!40101 SET @OLD_CHARACTER_SET_RESULTS=@@CHARACTER_SET_RESULTS */;
/*!40101 SET @OLD_COLLATION_CONNECTION=@@COLLATION_CONNECTION */;
/*!50503 SET NAMES utf8 */;
/*!40103 SET @OLD_TIME_ZONE=@@TIME_ZONE */;
/*!40103 SET TIME_ZONE='+00:00' */;
/*!40014 SET @OLD_UNIQUE_CHECKS=@@UNIQUE_CHECKS, UNIQUE_CHECKS=0 */;
/*!40014 SET @OLD_FOREIGN_KEY_CHECKS=@@FOREIGN_KEY_CHECKS, FOREIGN_KEY_CHECKS=0 */;
/*!40101 SET @OLD_SQL_MODE=@@SQL_MODE, SQL_MODE='NO_AUTO_VALUE_ON_ZERO' */;
/*!40111 SET @OLD_SQL_NOTES=@@SQL_NOTES, SQL_NOTES=0 */;

--
-- Table structure for table `email_history`
--

DROP TABLE IF EXISTS `email_history`;
/*!40101 SET @saved_cs_client     = @@character_set_client */;
/*!50503 SET character_set_client = utf8mb4 */;
CREATE TABLE `email_history` (
  `email_history_id` int NOT NULL AUTO_INCREMENT,
  `recipient_user_id` int DEFAULT NULL,
  `recipient_name` varchar(150) NOT NULL,
  `recipient_email` varchar(255) NOT NULL,
  `email_subject` varchar(255) NOT NULL,
  `email_message` text,
  `email_type` enum('Automatic','Manual') NOT NULL,
  `email_status` enum('Sent','Failed') NOT NULL DEFAULT 'Sent',
  `error_message` text,
  `sent_at` datetime NOT NULL DEFAULT CURRENT_TIMESTAMP,
  PRIMARY KEY (`email_history_id`),
  KEY `idx_email_sent_at` (`sent_at`),
  KEY `idx_email_recipient_name` (`recipient_name`),
  KEY `idx_email_type` (`email_type`),
  KEY `idx_email_status` (`email_status`)
) ENGINE=InnoDB AUTO_INCREMENT=12 DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_ai_ci;
/*!40101 SET character_set_client = @saved_cs_client */;

--
-- Dumping data for table `email_history`
--

LOCK TABLES `email_history` WRITE;
/*!40000 ALTER TABLE `email_history` DISABLE KEYS */;
INSERT INTO `email_history` VALUES (1,3,'Arun Kumar','arun@example.com','aaaa','bbbbb','Manual','Sent',NULL,'2026-12-10 10:36:03'),(2,6,'Hanish','yashwanthyashu282004@gmail.com','aaaa','bbbbb','Manual','Sent',NULL,'2026-12-10 10:36:08'),(3,1,'John Doe','john@example.com','aaaa','bbbbb','Manual','Sent',NULL,'2026-12-10 10:36:14'),(4,5,'Kiran Raj','kiran@example.com','aaaa','bbbbb','Manual','Sent',NULL,'2026-12-10 10:36:19'),(5,13,'Manager 1','yashwanthyashu2820041@gmail.com','aaaa','bbbbb','Manual','Sent',NULL,'2026-12-10 10:36:25'),(6,14,'Manager 2','manager2@example.com','aaaa','bbbbb','Manual','Sent',NULL,'2026-12-10 10:36:30'),(7,4,'Priya Sharma','priya@example.com','aaaa','bbbbb','Manual','Sent',NULL,'2026-12-10 10:36:35'),(8,2,'Rahul','rashul@example.com','aaaa','bbbbb','Manual','Sent',NULL,'2026-12-10 10:36:41'),(9,7,'Venu','venu@example.com','aaaa','bbbbb','Manual','Sent',NULL,'2026-12-10 10:36:45'),(10,13,'Manager 1','yashwanthyashu2820041@gmail.com','leave','leave approved','Manual','Sent',NULL,'2026-12-10 10:37:30'),(11,6,'Hanish','yashwanthyashu282004@gmail.com','leave','leave appoved','Manual','Sent',NULL,'2026-12-10 10:37:55');
/*!40000 ALTER TABLE `email_history` ENABLE KEYS */;
UNLOCK TABLES;
/*!40103 SET TIME_ZONE=@OLD_TIME_ZONE */;

/*!40101 SET SQL_MODE=@OLD_SQL_MODE */;
/*!40014 SET FOREIGN_KEY_CHECKS=@OLD_FOREIGN_KEY_CHECKS */;
/*!40014 SET UNIQUE_CHECKS=@OLD_UNIQUE_CHECKS */;
/*!40101 SET CHARACTER_SET_CLIENT=@OLD_CHARACTER_SET_CLIENT */;
/*!40101 SET CHARACTER_SET_RESULTS=@OLD_CHARACTER_SET_RESULTS */;
/*!40101 SET COLLATION_CONNECTION=@OLD_COLLATION_CONNECTION */;
/*!40111 SET SQL_NOTES=@OLD_SQL_NOTES */;

-- Dump completed on 2026-12-22 14:33:56
